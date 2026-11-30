using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using PoE2FilterSync.Models;
using PoE2FilterSync.Services;

var noBrowser = args.Any(a => a.Equals("--no-browser", StringComparison.OrdinalIgnoreCase));

var builder = WebApplication.CreateBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.AddSingleton<ConfigService>();
builder.Services.AddSingleton<SyncLogService>();
builder.Services.AddSingleton<WeGameDetectorService>();
builder.Services.AddSingleton<GitHubSyncService>();
builder.Services.AddSingleton<FilterPreviewService>();
builder.Services.AddHostedService<BackgroundSyncWorker>();

var tempConfig = new ConfigService().GetSnapshot();
int chosenPort = ResolvePort(args, tempConfig.Port);
var listenUrl = $"http://127.0.0.1:{chosenPort}";
builder.WebHost.UseUrls(listenUrl);

var app = builder.Build();
var logs = app.Services.GetRequiredService<SyncLogService>();
logs.Info($"PoE2 过滤器同步控制台已启动：{listenUrl}");

// Serve embedded index.html at root
app.MapGet("/", () =>
{
    var html = ReadEmbeddedText("index.html");
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapGet("/api/status", (
    ConfigService cfg,
    WeGameDetectorService wg,
    GitHubSyncService gh,
    SyncLogService logSvc) =>
{
    return Results.Ok(new
    {
        config = cfg.GetSnapshot(),
        configPath = cfg.ConfigPath,
        weGame = wg.Inspect(),
        localFilters = wg.ListLocalFilters(),
        remoteCatalog = gh.GetCachedCatalogWithLocalState(),
        logs = logSvc.GetAll(),
        serverUrl = listenUrl
    });
});

app.MapPost("/api/config", (AppConfig incoming, ConfigService cfg, SyncLogService logSvc) =>
{
    var updated = cfg.Update(c =>
    {
        if (!string.IsNullOrWhiteSpace(incoming.TargetFilterDir))
            c.TargetFilterDir = incoming.TargetFilterDir.Trim();
        c.ProxyMode = string.IsNullOrWhiteSpace(incoming.ProxyMode) ? "system" : incoming.ProxyMode.Trim();
        c.CustomProxyUrl = incoming.CustomProxyUrl?.Trim() ?? string.Empty;
        c.GithubMirrorPrefix = incoming.GithubMirrorPrefix?.Trim() ?? string.Empty;
        c.StripCustomSounds = incoming.StripCustomSounds;
        c.AutoSyncOnStart = incoming.AutoSyncOnStart;
        c.AutoSyncIntervalMinutes = Math.Max(0, incoming.AutoSyncIntervalMinutes);
        if (incoming.SelectedFilterPaths is not null)
        {
            c.SelectedFilterPaths = incoming.SelectedFilterPaths
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        if (incoming.ActiveFilterFileName is not null)
        {
            c.ActiveFilterFileName = incoming.ActiveFilterFileName;
        }
    });

    logSvc.Info("设置已保存。");
    return Results.Ok(updated);
});

app.MapGet("/api/remote-catalog", async (bool? force, GitHubSyncService gh, SyncLogService logSvc, CancellationToken ct) =>
{
    try
    {
        var catalog = await gh.FetchCatalogAsync(force ?? false, ct);
        return Results.Ok(catalog);
    }
    catch (Exception ex)
    {
        logSvc.Error($"拉取 GitHub 过滤器失败：{ex.Message}");
        return Results.Problem(
            title: "拉取 GitHub 过滤器失败",
            detail: ex.Message,
            statusCode: 502);
    }
});

app.MapPost("/api/sync", async (SyncRequest req, GitHubSyncService gh, SyncLogService logSvc, CancellationToken ct) =>
{
    try
    {
        var result = await gh.SyncSelectedFiltersAsync(req, ct);
        return result.Success ? Results.Ok(result) : Results.BadRequest(result);
    }
    catch (Exception ex)
    {
        logSvc.Error($"同步失败：{ex.Message}");
        return Results.Problem(
            title: "同步过滤器失败",
            detail: ex.Message,
            statusCode: 500);
    }
});

app.MapPost("/api/active-filter", (SetActiveFilterRequest req, WeGameDetectorService wg) =>
{
    if (string.IsNullOrWhiteSpace(req.FileName))
    {
        return Results.BadRequest(new { message = "文件名不能为空" });
    }

    var safeName = Path.GetFileName(req.FileName);
    var ok = wg.TrySetActiveFilterInIni(safeName, out var message);
    return ok ? Results.Ok(new { success = true, message }) : Results.BadRequest(new { success = false, message });
});

app.MapGet("/api/local-filter/preview", (string fileName, ConfigService cfg) =>
{
    var safeName = Path.GetFileName(fileName);
    var fullPath = Path.Combine(cfg.GetSnapshot().TargetFilterDir, safeName);
    if (!File.Exists(fullPath))
    {
        return Results.NotFound(new { message = "文件不存在" });
    }

    var lines = File.ReadLines(fullPath, Encoding.UTF8).Take(120);
    return Results.Ok(new { fileName = safeName, content = string.Join("\n", lines) });
});

app.MapPost("/api/preview-filter", async (
    FilterPreviewRequest req,
    ConfigService cfg,
    GitHubSyncService gh,
    FilterPreviewService previewSvc,
    CancellationToken ct) =>
{
    try
    {
        string filterName;
        string content;

        if (req.SourceType.Equals("local", StringComparison.OrdinalIgnoreCase))
        {
            var safeName = Path.GetFileName(req.Target);
            var fullPath = Path.Combine(cfg.GetSnapshot().TargetFilterDir, safeName);
            if (!File.Exists(fullPath))
            {
                return Results.NotFound(new { message = $"本地文件不存在：{safeName}" });
            }
            filterName = safeName;
            content = await File.ReadAllTextAsync(fullPath, Encoding.UTF8, ct);
        }
        else
        {
            var (name, remoteContent) = await gh.GetRemoteFilterContentAsync(req.Target, ct);
            filterName = name;
            content = remoteContent;
        }

        var result = previewSvc.Evaluate(filterName, req.SourceType, content, req.AreaLevel);
        return Results.Ok(result);
    }
    catch (Exception ex)
    {
        return Results.Problem(title: "过滤器预览失败", detail: ex.Message, statusCode: 500);
    }
});

app.MapDelete("/api/local-filter", (string fileName, ConfigService cfg, SyncLogService logSvc) =>
{
    var safeName = Path.GetFileName(fileName);
    if (!safeName.EndsWith(".filter", StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { message = "仅允许删除 .filter 文件" });
    }

    var dir = cfg.GetSnapshot().TargetFilterDir;
    var fullPath = Path.Combine(dir, safeName);
    if (!File.Exists(fullPath))
    {
        return Results.NotFound(new { message = "文件不存在" });
    }

    File.Delete(fullPath);
    if (string.Equals(cfg.GetSnapshot().ActiveFilterFileName, safeName, StringComparison.OrdinalIgnoreCase))
    {
        cfg.Update(c => c.ActiveFilterFileName = null);
    }

    logSvc.Info($"已删除本地过滤器：{safeName}");
    return Results.Ok(new { success = true, message = $"已删除 {safeName}" });
});

app.MapGet("/api/wegame-check", (WeGameDetectorService wg) =>
{
    return Results.Ok(wg.Inspect());
});

app.MapPost("/api/wegame-cleanup", (WeGameDetectorService wg) =>
{
    var (success, message) = wg.BackupAndRemoveWeGameFilters();
    return success
        ? Results.Ok(new { success, message })
        : Results.BadRequest(new { success, message });
});

app.MapPost("/api/wegame-fix-ini", (FixIniRequest req, WeGameDetectorService wg) =>
{
    var (success, message) = wg.FixWeGamePointerInIni(req.TargetFilterName);
    return success
        ? Results.Ok(new { success, message })
        : Results.BadRequest(new { success, message });
});

app.MapPost("/api/open-folder", (ConfigService cfg) =>
{
    var dir = cfg.GetSnapshot().TargetFilterDir;
    Directory.CreateDirectory(dir);
    Process.Start(new ProcessStartInfo
    {
        FileName = "explorer.exe",
        Arguments = $"\"{dir}\"",
        UseShellExecute = true
    });
    return Results.Ok(new { success = true, path = dir });
});

app.MapPost("/api/shutdown", (IHostApplicationLifetime lifetime) =>
{
    Task.Run(async () =>
    {
        await Task.Delay(300);
        lifetime.StopApplication();
    });
    return Results.Ok(new { message = "正在关闭服务..." });
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine("=================================================");
    Console.WriteLine("  PoE2 国服 NeverSink 过滤器自动同步控制台");
    Console.WriteLine($"  网页控制台地址: {listenUrl}");
    Console.WriteLine("  按 Ctrl+C 或在网页右上角点击「退出程序」关闭");
    Console.WriteLine("=================================================");

    if (!noBrowser)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = listenUrl,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }
});

app.Run();

static int ResolvePort(string[] cmdArgs, int preferred)
{
    for (int i = 0; i < cmdArgs.Length - 1; i++)
    {
        if (cmdArgs[i].Equals("--port", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(cmdArgs[i + 1], out int parsed) &&
            parsed is >= 1024 and <= 65535)
        {
            preferred = parsed;
            break;
        }
    }

    if (IsPortAvailable(preferred)) return preferred;

    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}

static bool IsPortAvailable(int port)
{
    try
    {
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        return true;
    }
    catch
    {
        return false;
    }
}

static string ReadEmbeddedText(string fileName)
{
    var asm = Assembly.GetExecutingAssembly();
    var resourceName = asm.GetManifestResourceNames()
        .FirstOrDefault(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));

    if (resourceName is null)
    {
        return "<h1>Missing embedded index.html</h1>";
    }

    using var stream = asm.GetManifestResourceStream(resourceName)!;
    using var reader = new StreamReader(stream, Encoding.UTF8);
    return reader.ReadToEnd();
}
