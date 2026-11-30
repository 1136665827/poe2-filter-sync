using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class BackgroundSyncWorker : BackgroundService
{
    private readonly ConfigService _configService;
    private readonly GitHubSyncService _syncService;
    private readonly SyncLogService _logs;

    public BackgroundSyncWorker(
        ConfigService configService,
        GitHubSyncService syncService,
        SyncLogService logs)
    {
        _configService = configService;
        _syncService = syncService;
        _logs = logs;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        var initialConfig = _configService.GetSnapshot();
        if (initialConfig.AutoSyncOnStart && initialConfig.SelectedFilterPaths.Count > 0)
        {
            await RunAutoSyncOnceAsync("启动自动同步", stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var cfg = _configService.GetSnapshot();
            int intervalMin = cfg.AutoSyncIntervalMinutes;
            var delay = intervalMin > 0
                ? TimeSpan.FromMinutes(Math.Max(5, intervalMin))
                : TimeSpan.FromMinutes(1);

            await Task.Delay(delay, stoppingToken);

            cfg = _configService.GetSnapshot();
            if (cfg.AutoSyncIntervalMinutes > 0 && cfg.SelectedFilterPaths.Count > 0)
            {
                await RunAutoSyncOnceAsync("定时自动同步", stoppingToken);
            }
        }
    }

    private async Task RunAutoSyncOnceAsync(string reason, CancellationToken ct)
    {
        try
        {
            _logs.Info($"开始执行{reason}...");
            var result = await _syncService.SyncSelectedFiltersAsync(new SyncRequest
            {
                ForceRefreshRemote = true
            }, ct);

            if (!result.Success)
            {
                _logs.Warn($"{reason}未完成：{result.Message}");
            }
        }
        catch (Exception ex)
        {
            _logs.Error($"{reason}失败：{ex.Message}");
        }
    }
}
