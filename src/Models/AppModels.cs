using System.Text.Json.Serialization;

namespace PoE2FilterSync.Models;

public sealed class AppConfig
{
    public string TargetFilterDir { get; set; } = GetDefaultFilterDir();
    public string ProxyMode { get; set; } = "system"; // system | direct | custom
    public string CustomProxyUrl { get; set; } = "http://127.0.0.1:7890";
    public string GithubMirrorPrefix { get; set; } = string.Empty;
    public string RepoOwner { get; set; } = "NeverSinkDev";
    public string RepoName { get; set; } = "NeverSink-Filter-for-PoE2";
    public string Branch { get; set; } = "main";
    public List<string> SelectedFilterPaths { get; set; } = new();
    public string? ActiveFilterFileName { get; set; }
    public bool StripCustomSounds { get; set; } = false;
    public bool AutoSyncOnStart { get; set; } = false;
    public int AutoSyncIntervalMinutes { get; set; } = 0;
    public string? LastSyncedVersion { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public int Port { get; set; } = 18520;

    public static string GetDefaultFilterDir()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(docs))
        {
            docs = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Documents");
        }
        return Path.Combine(docs, "My Games", "Path of Exile 2");
    }
}

public sealed class RemoteFilterInfo
{
    public string RepoPath { get; set; } = string.Empty;
    public string RepoFolder { get; set; } = string.Empty;
    public string RepoFolderLabel { get; set; } = string.Empty;
    public string OutputFileName { get; set; } = string.Empty;
    public int StrictnessOrder { get; set; }
    public string StrictnessKey { get; set; } = string.Empty;
    public string StrictnessLabel { get; set; } = string.Empty;
    public string StrictnessDescription { get; set; } = string.Empty;
    public string RecommendedFor { get; set; } = string.Empty;
    public string StyleName { get; set; } = "Default";
    public string StyleLabel { get; set; } = "Default (经典默认)";
    public string StyleDescription { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string? HeaderVersion { get; set; }
    public string? HeaderType { get; set; }
    public bool IsRecommended { get; set; }
    public bool IsSelected { get; set; }
    public bool IsInstalled { get; set; }
    public bool IsActive { get; set; }
}

public sealed class RemoteCatalogResponse
{
    public string RepoUrl { get; set; } = string.Empty;
    public string VersionTag { get; set; } = "main";
    public string? VersionTitle { get; set; }
    public string? PublishedAt { get; set; }
    public string SourceType { get; set; } = "github";
    public DateTimeOffset FetchedAt { get; set; }
    public List<RemoteFilterInfo> Filters { get; set; } = new();
    public int SoundFileCount { get; set; }
}

public sealed class LocalFilterFileInfo
{
    public string FileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTimeOffset LastModified { get; set; }
    public bool IsManagedNeverSink { get; set; }
    public bool IsActiveInConfig { get; set; }
    public string? HeaderPreview { get; set; }
}

public sealed class IniFilterInspection
{
    public string IniFileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string? ItemFilterValue { get; set; }
    public string? ItemFilterTypeValue { get; set; }
    public bool PointsToWeGame { get; set; }
}

public sealed class WeGameCheckResult
{
    public string OverallStatus { get; set; } = "unknown"; // ok | warning | conflict
    public string StatusTitle { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public bool IsWeGameRunning { get; set; }
    public bool IsGameRunning { get; set; }
    public bool WeGameFiltersFolderExists { get; set; }
    public List<string> FoundWeGameFilterDirs { get; set; } = new();
    public int WeGameFiltersFileCount { get; set; }
    public DateTimeOffset? WeGameFiltersLastWrite { get; set; }
    public bool ActiveIniPointsToWeGame { get; set; }
    public string? ActiveIniFilterValue { get; set; }
    public List<IniFilterInspection> IniInspections { get; set; } = new();
    public string HonestLimitationNote { get; set; } = string.Empty;
    public DateTimeOffset CheckedAt { get; set; }
}

public sealed class SyncResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? VersionTag { get; set; }
    public List<string> SyncedFiles { get; set; } = new();
    public int CopiedSoundFiles { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
}

public sealed class LogEntry
{
    public DateTimeOffset Timestamp { get; set; }
    public string Level { get; set; } = "INFO";
    public string Message { get; set; } = string.Empty;
}

public sealed class SyncRequest
{
    public List<string>? SelectedFilterPaths { get; set; }
    public string? ActiveFilterFileName { get; set; }
    public bool? StripCustomSounds { get; set; }
    public bool ForceRefreshRemote { get; set; } = true;
}

public sealed class SetActiveFilterRequest
{
    public string FileName { get; set; } = string.Empty;
    public bool UpdateGameIni { get; set; } = true;
}

public sealed class FixIniRequest
{
    public string? TargetFilterName { get; set; }
}

public sealed class FilterPreviewRequest
{
    public string SourceType { get; set; } = "remote"; // remote | local
    public string Target { get; set; } = string.Empty; // repoPath or fileName
    public int AreaLevel { get; set; } = 78;
}

public sealed class FilterPreviewItemResult
{
    public string DisplayNameZh { get; set; } = string.Empty;
    public string BaseType { get; set; } = string.Empty;
    public string ItemClass { get; set; } = string.Empty;
    public string Rarity { get; set; } = "Normal";
    public string Category { get; set; } = string.Empty;
    public string DetailTag { get; set; } = string.Empty;
    public bool Visible { get; set; } = true;
    public int FontSize { get; set; } = 32;
    public string TextColor { get; set; } = "rgba(200, 200, 200, 1)";
    public string BackgroundColor { get; set; } = "rgba(0, 0, 0, 0.78)";
    public string BorderColor { get; set; } = "rgba(120, 120, 120, 0.7)";
    public string? BeamColor { get; set; }
    public string? MinimapIcon { get; set; }
    public string? AlertSound { get; set; }
    public int MatchedLine { get; set; }
    public string? MatchedComment { get; set; }
}

public sealed class FilterPreviewResponse
{
    public string FilterName { get; set; } = string.Empty;
    public string SourceType { get; set; } = string.Empty;
    public int AreaLevel { get; set; }
    public int TotalRulesParsed { get; set; }
    public List<FilterPreviewItemResult> Items { get; set; } = new();
}
