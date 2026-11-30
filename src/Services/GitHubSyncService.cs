using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class GitHubSyncService
{
    private readonly ConfigService _configService;
    private readonly SyncLogService _logs;
    private readonly WeGameDetectorService _weGameDetector;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private byte[]? _cachedZipBytes;
    private RemoteCatalogResponse? _cachedCatalog;

    public GitHubSyncService(
        ConfigService configService,
        SyncLogService logs,
        WeGameDetectorService weGameDetector)
    {
        _configService = configService;
        _logs = logs;
        _weGameDetector = weGameDetector;
    }

    public async Task<RemoteCatalogResponse> FetchCatalogAsync(bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _cachedCatalog is not null && _cachedZipBytes is not null)
        {
            return EnrichCatalogWithLocalState(_cachedCatalog);
        }

        await _syncLock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _cachedCatalog is not null && _cachedZipBytes is not null)
            {
                return EnrichCatalogWithLocalState(_cachedCatalog);
            }

            var config = _configService.GetSnapshot();
            using var client = CreateHttpClient(config);

            var (versionTag, versionTitle, publishedAt, downloadUrl, sourceType) =
                await ResolveDownloadTargetAsync(client, config, ct);

            _logs.Info($"正在下载 NeverSink PoE2 过滤器压缩包 ({versionTag})...");
            var zipBytes = await client.GetByteArrayAsync(downloadUrl, ct);
            _cachedZipBytes = zipBytes;

            var catalog = ParseZipCatalog(zipBytes, config, versionTag, versionTitle, publishedAt, sourceType);
            _cachedCatalog = catalog;
            _logs.Info($"成功解析仓库过滤器：共发现 {catalog.Filters.Count} 个 .filter 文件，{catalog.SoundFileCount} 个音频文件。");

            return EnrichCatalogWithLocalState(catalog);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public async Task<SyncResult> SyncSelectedFiltersAsync(SyncRequest request, CancellationToken ct)
    {
        var config = _configService.Update(c =>
        {
            if (request.SelectedFilterPaths is not null)
            {
                c.SelectedFilterPaths = request.SelectedFilterPaths
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            if (request.ActiveFilterFileName is not null)
            {
                c.ActiveFilterFileName = string.IsNullOrWhiteSpace(request.ActiveFilterFileName)
                    ? null
                    : request.ActiveFilterFileName;
            }
            if (request.StripCustomSounds.HasValue)
            {
                c.StripCustomSounds = request.StripCustomSounds.Value;
            }
        });

        if (config.SelectedFilterPaths.Count == 0)
        {
            return new SyncResult
            {
                Success = false,
                Message = "请先在列表中至少勾选一个需要同步的过滤器版本。",
                SyncedAt = DateTimeOffset.Now
            };
        }

        var catalog = await FetchCatalogAsync(request.ForceRefreshRemote, ct);

        await _syncLock.WaitAsync(ct);
        try
        {
            if (_cachedZipBytes is null)
            {
                throw new InvalidOperationException("仓库压缩包缓存为空，请重试刷新。");
            }

            Directory.CreateDirectory(config.TargetFilterDir);

            using var ms = new MemoryStream(_cachedZipBytes);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

            var selectedSet = new HashSet<string>(config.SelectedFilterPaths, StringComparer.OrdinalIgnoreCase);
            var catalogMap = catalog.Filters.ToDictionary(f => f.RepoPath, StringComparer.OrdinalIgnoreCase);

            var syncedFiles = new List<string>();
            int copiedSoundFiles = 0;

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;

                var repoPath = StripArchiveRoot(entry.FullName);
                if (string.IsNullOrWhiteSpace(repoPath)) continue;

                // Copy any custom audio files (.mp3 / .wav) included in the repo
                if (entry.Name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                    entry.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    var soundDest = Path.Combine(config.TargetFilterDir, entry.Name);
                    await using var entryStream = entry.Open();
                    await using var fileStream = File.Create(soundDest);
                    await entryStream.CopyToAsync(fileStream, ct);
                    copiedSoundFiles++;
                    continue;
                }

                if (!selectedSet.Contains(repoPath) || !catalogMap.TryGetValue(repoPath, out var meta))
                {
                    continue;
                }

                string content;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    content = await reader.ReadToEndAsync(ct);
                }

                if (config.StripCustomSounds)
                {
                    content = FilterCatalogHelper.MakeCustomSoundsSafe(content);
                }

                var destPath = Path.Combine(config.TargetFilterDir, meta.OutputFileName);
                await File.WriteAllTextAsync(destPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct);
                syncedFiles.Add(meta.OutputFileName);
            }

            if (syncedFiles.Count == 0)
            {
                return new SyncResult
                {
                    Success = false,
                    Message = "在最新仓库中没有匹配到你勾选的过滤器路径，请重新刷新列表后再试。",
                    VersionTag = catalog.VersionTag,
                    SyncedAt = DateTimeOffset.Now
                };
            }

            // Ensure an active filter is set if none or no longer present
            var activeFile = config.ActiveFilterFileName;
            if (string.IsNullOrWhiteSpace(activeFile) ||
                !syncedFiles.Contains(activeFile, StringComparer.OrdinalIgnoreCase))
            {
                var preferred = syncedFiles.FirstOrDefault(f => f.Contains("2-SEMI-STRICT", StringComparison.OrdinalIgnoreCase))
                                ?? syncedFiles.First();
                activeFile = preferred;
            }

            var now = DateTimeOffset.Now;
            _configService.Update(c =>
            {
                c.LastSyncedVersion = catalog.VersionTag;
                c.LastSyncedAt = now;
                c.ActiveFilterFileName = activeFile;
            });

            if (!string.IsNullOrWhiteSpace(activeFile))
            {
                _weGameDetector.TrySetActiveFilterInIni(activeFile, out _);
            }

            _logs.Info($"同步完成！版本 {catalog.VersionTag}，已写入 {syncedFiles.Count} 个过滤器到 {config.TargetFilterDir}");

            return new SyncResult
            {
                Success = true,
                Message = $"成功同步 {syncedFiles.Count} 个过滤器（版本：{catalog.VersionTag}）",
                VersionTag = catalog.VersionTag,
                SyncedFiles = syncedFiles,
                CopiedSoundFiles = copiedSoundFiles,
                SyncedAt = now
            };
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public RemoteCatalogResponse? GetCachedCatalogWithLocalState()
    {
        return _cachedCatalog is null ? null : EnrichCatalogWithLocalState(_cachedCatalog);
    }

    public async Task<(string FileName, string Content)> GetRemoteFilterContentAsync(string repoPath, CancellationToken ct)
    {
        await FetchCatalogAsync(forceRefresh: false, ct);

        await _syncLock.WaitAsync(ct);
        try
        {
            if (_cachedZipBytes is null)
            {
                throw new InvalidOperationException("仓库压缩包尚未就绪，请先刷新 GitHub 列表。");
            }

            using var ms = new MemoryStream(_cachedZipBytes);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                var entryRepoPath = StripArchiveRoot(entry.FullName);
                if (!string.Equals(entryRepoPath, repoPath, StringComparison.OrdinalIgnoreCase)) continue;

                using var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var content = await reader.ReadToEndAsync(ct);
                return (entry.Name, content);
            }

            throw new FileNotFoundException($"在仓库中未找到过滤器：{repoPath}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private RemoteCatalogResponse EnrichCatalogWithLocalState(RemoteCatalogResponse source)
    {
        var config = _configService.GetSnapshot();
        var selectedSet = new HashSet<string>(config.SelectedFilterPaths, StringComparer.OrdinalIgnoreCase);

        var installedFiles = Directory.Exists(config.TargetFilterDir)
            ? Directory.GetFiles(config.TargetFilterDir, "*.filter")
                .Select(Path.GetFileName)
                .Where(n => n is not null)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)!
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var enrichedFilters = source.Filters.Select(f => new RemoteFilterInfo
        {
            RepoPath = f.RepoPath,
            RepoFolder = f.RepoFolder,
            RepoFolderLabel = f.RepoFolderLabel,
            OutputFileName = f.OutputFileName,
            StrictnessOrder = f.StrictnessOrder,
            StrictnessKey = f.StrictnessKey,
            StrictnessLabel = f.StrictnessLabel,
            StrictnessDescription = f.StrictnessDescription,
            RecommendedFor = f.RecommendedFor,
            StyleName = f.StyleName,
            StyleLabel = f.StyleLabel,
            StyleDescription = f.StyleDescription,
            SizeBytes = f.SizeBytes,
            HeaderVersion = f.HeaderVersion,
            HeaderType = f.HeaderType,
            IsRecommended = f.IsRecommended,
            IsSelected = selectedSet.Contains(f.RepoPath),
            IsInstalled = installedFiles.Contains(f.OutputFileName),
            IsActive = string.Equals(config.ActiveFilterFileName, f.OutputFileName, StringComparison.OrdinalIgnoreCase)
        }).ToList();

        return new RemoteCatalogResponse
        {
            RepoUrl = source.RepoUrl,
            VersionTag = source.VersionTag,
            VersionTitle = source.VersionTitle,
            PublishedAt = source.PublishedAt,
            SourceType = source.SourceType,
            FetchedAt = source.FetchedAt,
            Filters = enrichedFilters,
            SoundFileCount = source.SoundFileCount
        };
    }

    private async Task<(string Tag, string? Title, string? PublishedAt, string DownloadUrl, string SourceType)>
        ResolveDownloadTargetAsync(HttpClient client, AppConfig config, CancellationToken ct)
    {
        var rawBranchZip = $"https://github.com/{config.RepoOwner}/{config.RepoName}/archive/refs/heads/{config.Branch}.zip";

        try
        {
            var releaseApi = ApplyMirror($"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases/latest", config);
            using var resp = await client.GetAsync(releaseApi, ct);
            if (resp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                var root = doc.RootElement;
                var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? config.Branch : config.Branch;
                var name = root.TryGetProperty("name", out var n) ? n.GetString() : tag;
                var published = root.TryGetProperty("published_at", out var p) ? p.GetString() : null;

                string? assetZipUrl = null;
                if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var assetName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                        if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                            asset.TryGetProperty("browser_download_url", out var urlProp))
                        {
                            assetZipUrl = urlProp.GetString();
                            break;
                        }
                    }
                }

                var zipUrl = assetZipUrl ?? $"https://github.com/{config.RepoOwner}/{config.RepoName}/archive/refs/tags/{tag}.zip";
                return (tag, name, published, ApplyMirror(zipUrl, config), "release");
            }
        }
        catch (Exception ex)
        {
            _logs.Warn($"读取 GitHub Release 元数据失败，将回退到 {config.Branch} 分支压缩包：{ex.Message}");
        }

        // Fallback to main branch archive
        try
        {
            var commitApi = ApplyMirror($"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/commits/{config.Branch}", config);
            using var cResp = await client.GetAsync(commitApi, ct);
            if (cResp.IsSuccessStatusCode)
            {
                using var cDoc = JsonDocument.Parse(await cResp.Content.ReadAsStringAsync(ct));
                var sha = cDoc.RootElement.TryGetProperty("sha", out var s) ? s.GetString() : null;
                var shortSha = sha is { Length: >= 7 } ? sha[..7] : config.Branch;
                var commitDate = cDoc.RootElement.TryGetProperty("commit", out var cm) &&
                                 cm.TryGetProperty("committer", out var cmtr) &&
                                 cmtr.TryGetProperty("date", out var dt)
                    ? dt.GetString()
                    : null;
                return ($"{config.Branch}@{shortSha}", $"最新 {config.Branch} 分支", commitDate, ApplyMirror(rawBranchZip, config), "branch");
            }
        }
        catch
        {
            // Ignore commit metadata failure and still download archive directly
        }

        return (config.Branch, $"{config.Branch} 分支", null, ApplyMirror(rawBranchZip, config), "branch");
    }

    private static RemoteCatalogResponse ParseZipCatalog(
        byte[] zipBytes,
        AppConfig config,
        string versionTag,
        string? versionTitle,
        string? publishedAt,
        string sourceType)
    {
        var filters = new List<RemoteFilterInfo>();
        int soundCount = 0;

        using var ms = new MemoryStream(zipBytes);
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            if (entry.Name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                entry.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                soundCount++;
                continue;
            }

            if (!entry.Name.EndsWith(".filter", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var repoPath = StripArchiveRoot(entry.FullName);
            if (string.IsNullOrWhiteSpace(repoPath)) continue;

            using var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var content = reader.ReadToEnd();
            filters.Add(FilterCatalogHelper.ClassifyFilter(repoPath, content, entry.Length));
        }

        var ordered = filters
            .OrderBy(f => f.RepoFolder == "ROOT" ? 0 : 1)
            .ThenBy(f => f.RepoFolder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.StrictnessOrder)
            .ThenBy(f => f.OutputFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RemoteCatalogResponse
        {
            RepoUrl = $"https://github.com/{config.RepoOwner}/{config.RepoName}",
            VersionTag = versionTag,
            VersionTitle = versionTitle,
            PublishedAt = publishedAt,
            SourceType = sourceType,
            FetchedAt = DateTimeOffset.Now,
            Filters = ordered,
            SoundFileCount = soundCount
        };
    }

    private static string StripArchiveRoot(string entryFullName)
    {
        var normalized = entryFullName.Replace('\\', '/').TrimStart('/');
        var firstSlash = normalized.IndexOf('/');
        return firstSlash >= 0 ? normalized[(firstSlash + 1)..] : normalized;
    }

    private static string ApplyMirror(string url, AppConfig config)
    {
        var prefix = config.GithubMirrorPrefix?.Trim();
        if (string.IsNullOrWhiteSpace(prefix)) return url;
        // Do not apply mirror prefix to api.github.com if user entered a gh-proxy style prefix, unless prefix itself handles it;
        // standard prefixes like https://gh-proxy.com/ work for github.com file downloads.
        if (url.StartsWith("https://api.github.com/", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }
        if (!prefix.EndsWith('/')) prefix += "/";
        return prefix + url;
    }

    private static HttpClient CreateHttpClient(AppConfig config)
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };

        switch (config.ProxyMode?.ToLowerInvariant())
        {
            case "direct":
                handler.UseProxy = false;
                break;
            case "custom" when !string.IsNullOrWhiteSpace(config.CustomProxyUrl):
                handler.UseProxy = true;
                handler.Proxy = new WebProxy(config.CustomProxyUrl.Trim());
                break;
            default: // "system"
                handler.UseProxy = true;
                handler.Proxy = WebRequest.GetSystemWebProxy();
                break;
        }

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(45)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PoE2FilterSync/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
