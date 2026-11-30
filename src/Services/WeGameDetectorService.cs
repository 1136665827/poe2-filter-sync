using System.Diagnostics;
using System.Text;
using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class WeGameDetectorService
{
    private readonly ConfigService _configService;
    private readonly SyncLogService _logs;

    public WeGameDetectorService(ConfigService configService, SyncLogService logs)
    {
        _configService = configService;
        _logs = logs;
    }

    public WeGameCheckResult Inspect()
    {
        var config = _configService.GetSnapshot();
        var targetDir = config.TargetFilterDir;

        var processes = Process.GetProcesses();
        bool isWeGameRunning = processes.Any(p =>
            p.ProcessName.Contains("wegame", StringComparison.OrdinalIgnoreCase) ||
            p.ProcessName.Contains("tgp_daemon", StringComparison.OrdinalIgnoreCase));
        bool isGameRunning = processes.Any(p =>
            p.ProcessName.Contains("PathOfExile", StringComparison.OrdinalIgnoreCase));

        var candidateBaseDirs = GetCandidateBaseDirs(targetDir);

        var foundWeGameFilterDirs = new List<string>();
        int weGameFilterFileCount = 0;
        DateTimeOffset? latestWeGameWrite = null;

        foreach (var baseDir in candidateBaseDirs)
        {
            var wgDir = Path.Combine(baseDir, "WeGameFilters");
            if (!Directory.Exists(wgDir)) continue;

            foundWeGameFilterDirs.Add(wgDir);
            var files = Directory.GetFiles(wgDir, "*.filter", SearchOption.AllDirectories);
            weGameFilterFileCount += files.Length;

            foreach (var file in files)
            {
                var wt = new DateTimeOffset(File.GetLastWriteTime(file));
                if (latestWeGameWrite is null || wt > latestWeGameWrite)
                {
                    latestWeGameWrite = wt;
                }
            }
        }

        var iniInspections = new List<IniFilterInspection>();
        bool activeIniPointsToWeGame = false;
        string? activeIniFilterValue = null;

        foreach (var baseDir in candidateBaseDirs)
        {
            if (!Directory.Exists(baseDir)) continue;

            foreach (var iniPath in Directory.GetFiles(baseDir, "*.ini"))
            {
                var inspection = InspectIniFile(iniPath);
                if (inspection is null) continue;
                iniInspections.Add(inspection);

                if (!string.IsNullOrWhiteSpace(inspection.ItemFilterValue))
                {
                    activeIniFilterValue ??= inspection.ItemFilterValue;
                    if (inspection.PointsToWeGame)
                    {
                        activeIniPointsToWeGame = true;
                        activeIniFilterValue = inspection.ItemFilterValue;
                    }
                }
            }
        }

        string status;
        string title;
        string summary;

        if (activeIniPointsToWeGame)
        {
            status = "conflict";
            title = "检测到游戏配置正指向 WeGameFilters！";
            summary = $"游戏配置文件中的 item_filter 当前指向 \"{activeIniFilterValue}\"。这意味着国服游戏当前仍在加载 WeGame 助手的过滤方案，请务必在 WeGame 助手设置中关闭【物品掉落过滤】，并在游戏内切换为本地 NeverSink 过滤器。";
        }
        else if (foundWeGameFilterDirs.Count > 0)
        {
            status = "warning";
            title = "存在 WeGameFilters 残留目录（建议核对助手开关）";
            summary = $"在本地发现了 WeGameFilters 目录（共 {weGameFilterFileCount} 个文件" +
                      (latestWeGameWrite.HasValue ? $"，最近更新于 {latestWeGameWrite:yyyy-MM-dd HH:mm}" : "") +
                      "）。即使你已关闭 WeGame 开关，该目录也不会自动删除；如果最近更新时间为今天，说明 WeGame 助手可能仍然处于开启状态。";
        }
        else
        {
            status = "ok";
            title = "未发现 WeGame 过滤占用或残留";
            summary = "游戏配置未指向 WeGameFilters，本地也未检测到 WeGameFilters 目录。";
        }

        return new WeGameCheckResult
        {
            OverallStatus = status,
            StatusTitle = title,
            Summary = summary,
            IsWeGameRunning = isWeGameRunning,
            IsGameRunning = isGameRunning,
            WeGameFiltersFolderExists = foundWeGameFilterDirs.Count > 0,
            FoundWeGameFilterDirs = foundWeGameFilterDirs,
            WeGameFiltersFileCount = weGameFilterFileCount,
            WeGameFiltersLastWrite = latestWeGameWrite,
            ActiveIniPointsToWeGame = activeIniPointsToWeGame,
            ActiveIniFilterValue = activeIniFilterValue,
            IniInspections = iniInspections,
            HonestLimitationNote = "说明：WeGame 客户端没有开放读取助手 UI 开关状态的公开接口，其开关状态部分保存在 WeGame 内部或云端。本工具通过检查游戏 .ini 配置指向和 WeGameFilters 目录变动进行客观诊断；最稳妥的确认方式仍是在 WeGame「流放之路：降临专区 → 右下角辅助设置 → 游戏辅助 → 物品掉落过滤」中确认开关为关闭状态。",
            CheckedAt = DateTimeOffset.Now
        };
    }

    public List<LocalFilterFileInfo> ListLocalFilters()
    {
        var config = _configService.GetSnapshot();
        var dir = config.TargetFilterDir;
        var result = new List<LocalFilterFileInfo>();

        if (!Directory.Exists(dir))
        {
            return result;
        }

        var check = Inspect();
        var iniActive = check.ActiveIniFilterValue;

        foreach (var path in Directory.GetFiles(dir, "*.filter").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(path);
            string? preview = null;
            try
            {
                var lines = File.ReadLines(path).Take(6);
                preview = string.Join(" | ", lines.Select(l => l.Trim()).Where(l => !string.IsNullOrEmpty(l)));
            }
            catch
            {
                // ignore preview read issues
            }

            var isActive = string.Equals(config.ActiveFilterFileName, info.Name, StringComparison.OrdinalIgnoreCase) ||
                           (!string.IsNullOrWhiteSpace(iniActive) &&
                            string.Equals(Path.GetFileName(iniActive), info.Name, StringComparison.OrdinalIgnoreCase));

            result.Add(new LocalFilterFileInfo
            {
                FileName = info.Name,
                FullPath = info.FullName,
                SizeBytes = info.Length,
                LastModified = new DateTimeOffset(info.LastWriteTime),
                IsManagedNeverSink = info.Name.Contains("NeverSink", StringComparison.OrdinalIgnoreCase),
                IsActiveInConfig = isActive,
                HeaderPreview = preview
            });
        }

        return result;
    }

    public bool TrySetActiveFilterInIni(string fileName, out string message)
    {
        var config = _configService.GetSnapshot();
        _configService.Update(c => c.ActiveFilterFileName = fileName);

        var candidateDirs = GetCandidateBaseDirs(config.TargetFilterDir).Where(Directory.Exists).ToList();
        if (candidateDirs.Count == 0)
        {
            message = $"已记录主用过滤器为 {fileName}（目标目录尚未创建，同步后会自动生成）。";
            return true;
        }

        if (IsGameProcessRunning())
        {
            message = $"已记录主用过滤器为 {fileName}，但检测到游戏正在运行，为防止冲突未直接改写 .ini；请在游戏内按 Esc → 设置 → 物品过滤 刷新并选择 \"{fileName}\"。";
            return true;
        }

        var (updated, readOnlyFiles, foundAnyIni) = RewriteFilterInIniFiles(candidateDirs, fileName, createIfMissing: true);
        if (!foundAnyIni)
        {
            message = $"已记录主用过滤器为 {fileName}。未检测到游戏 .ini 配置文件（首次启动过游戏后会生成），届时在游戏设置里下拉选择即可。";
            return true;
        }

        if (readOnlyFiles.Count > 0)
        {
            message = $"已记录主用过滤器为 {fileName}，但以下配置文件被设为“只读”无法写入：{string.Join("、", readOnlyFiles)}";
            _logs.Warn(message);
            return false;
        }

        message = updated > 0
            ? $"已将 \"{fileName}\" 设为当前主用过滤器，并写入 {updated} 个游戏配置文件！"
            : $"已将 \"{fileName}\" 设为当前主用过滤器；请在游戏设置内选择该文件加载。";
        _logs.Info(message);
        return true;
    }

    public (bool Success, string Message) FixWeGamePointerInIni(string? targetFilterName)
    {
        var config = _configService.GetSnapshot();
        if (IsGameProcessRunning())
        {
            return (false, "检测到 PoE2 游戏正在运行！请先退出游戏，再通过网页修改 .ini，否则游戏退出时会覆盖你的修改。");
        }

        var safeTarget = string.IsNullOrWhiteSpace(targetFilterName)
            ? string.Empty
            : Path.GetFileName(targetFilterName.Trim());

        var candidateDirs = GetCandidateBaseDirs(config.TargetFilterDir).Where(Directory.Exists).ToList();
        var (updated, readOnlyFiles, foundAnyIni) = RewriteFilterInIniFiles(
            candidateDirs,
            safeTarget,
            createIfMissing: !string.IsNullOrEmpty(safeTarget));

        if (!foundAnyIni)
        {
            return (false, "未找到游戏的 *Config*.ini 配置文件，无需修改。");
        }

        if (readOnlyFiles.Count > 0)
        {
            var err = $"修改失败，以下配置文件处于「只读」状态：{string.Join("、", readOnlyFiles)}。请右键文件取消只读后重试。";
            _logs.Warn(err);
            return (false, err);
        }

        if (!string.IsNullOrEmpty(safeTarget))
        {
            _configService.Update(c => c.ActiveFilterFileName = safeTarget);
        }

        var actionDesc = string.IsNullOrEmpty(safeTarget)
            ? "清空 item_filter 指向（不再指向 WeGameFilters）"
            : $"将 item_filter 改写为本地过滤器 \"{safeTarget}\"";
        var msg = updated > 0
            ? $"已{actionDesc}，共更新 {updated} 个 .ini 文件（修改前已生成 .bak 备份）。注意：仍建议在 WeGame 助手中关闭「物品掉落过滤」开关，防止下次通过 WeGame 启动时被改回。"
            : $"所有检测到的 .ini 文件均未指向或无需更改。";
        _logs.Info(msg);
        return (true, msg);
    }

    private (int Updated, List<string> ReadOnlyFiles, bool FoundAnyIni) RewriteFilterInIniFiles(
        IEnumerable<string> baseDirs,
        string newFilterValue,
        bool createIfMissing)
    {
        var iniPaths = baseDirs
            .SelectMany(d => Directory.GetFiles(d, "*Config*.ini"))
            .Where(p => !Path.GetFileName(p).StartsWith("wegame_", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        int updated = 0;
        var readOnlyFiles = new List<string>();

        foreach (var iniPath in iniPaths)
        {
            try
            {
                if (File.GetAttributes(iniPath).HasFlag(FileAttributes.ReadOnly))
                {
                    readOnlyFiles.Add(Path.GetFileName(iniPath));
                    continue;
                }

                var lines = File.ReadAllLines(iniPath, Encoding.UTF8).ToList();
                bool foundItemFilter = false;
                bool changed = false;
                int uiSectionEndIndex = -1;
                bool inUiSection = false;

                for (int i = 0; i < lines.Count; i++)
                {
                    var trimmed = lines[i].Trim();
                    if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                    {
                        if (inUiSection && uiSectionEndIndex < 0)
                        {
                            uiSectionEndIndex = i;
                        }
                        inUiSection = trimmed.Equals("[UI]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    if (inUiSection)
                    {
                        uiSectionEndIndex = i + 1;
                    }

                    if (trimmed.StartsWith("item_filter=", StringComparison.OrdinalIgnoreCase))
                    {
                        var desired = $"item_filter={newFilterValue}";
                        if (!string.Equals(lines[i].Trim(), desired, StringComparison.Ordinal))
                        {
                            lines[i] = desired;
                            changed = true;
                        }
                        foundItemFilter = true;
                    }
                    else if (trimmed.StartsWith("item_filter_type=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.Equals(lines[i].Trim(), "item_filter_type=local", StringComparison.Ordinal))
                        {
                            lines[i] = "item_filter_type=local";
                            changed = true;
                        }
                    }
                }

                if (!foundItemFilter && createIfMissing && !string.IsNullOrEmpty(newFilterValue))
                {
                    var lineToInsert = $"item_filter={newFilterValue}";
                    if (uiSectionEndIndex >= 0 && uiSectionEndIndex <= lines.Count)
                    {
                        lines.Insert(uiSectionEndIndex, lineToInsert);
                    }
                    else
                    {
                        lines.Add("[UI]");
                        lines.Add(lineToInsert);
                    }
                    changed = true;
                }

                if (changed)
                {
                    File.Copy(iniPath, iniPath + ".bak", overwrite: true);
                    File.WriteAllLines(iniPath, lines, Encoding.UTF8);
                    updated++;
                }
            }
            catch (Exception ex)
            {
                _logs.Warn($"更新配置文件 {Path.GetFileName(iniPath)} 失败：{ex.Message}");
            }
        }

        return (updated, readOnlyFiles, iniPaths.Count > 0);
    }

    private static HashSet<string> GetCandidateBaseDirs(string? targetDir)
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(targetDir))
        {
            dirs.Add(targetDir);
        }

        var defaultDocsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Documents", "My Games", "Path of Exile 2");
        dirs.Add(defaultDocsDir);
        return dirs;
    }

    private static bool IsGameProcessRunning() =>
        Process.GetProcesses().Any(p => p.ProcessName.Contains("PathOfExile", StringComparison.OrdinalIgnoreCase));

    public (bool Success, string Message) BackupAndRemoveWeGameFilters()
    {
        var check = Inspect();
        if (check.FoundWeGameFilterDirs.Count == 0)
        {
            return (true, "未发现 WeGameFilters 目录，无需清理。");
        }

        if (check.IsWeGameRunning || check.IsGameRunning)
        {
            return (false, "检测到 WeGame 或游戏正在运行，请先在 WeGame 关闭「物品掉落过滤」并退出游戏后，再执行残留备份清理，以免目录被锁定或立刻重新生成。");
        }

        var movedDirs = new List<string>();
        foreach (var wgDir in check.FoundWeGameFilterDirs)
        {
            var parent = Path.GetDirectoryName(wgDir)!;
            var backupPath = Path.Combine(parent, $"WeGameFilters_Backup_{DateTime.Now:yyyyMMdd_HHmmss}");
            Directory.Move(wgDir, backupPath);
            movedDirs.Add(backupPath);
        }

        var msg = $"已将 WeGameFilters 目录安全备份移动至：{string.Join("；", movedDirs)}";
        _logs.Info(msg);
        return (true, msg);
    }

    private static IniFilterInspection? InspectIniFile(string iniPath)
    {
        try
        {
            string? itemFilter = null;
            string? itemFilterType = null;

            foreach (var rawLine in File.ReadLines(iniPath))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("item_filter=", StringComparison.OrdinalIgnoreCase))
                {
                    itemFilter = line["item_filter=".Length..].Trim();
                }
                else if (line.StartsWith("item_filter_type=", StringComparison.OrdinalIgnoreCase))
                {
                    itemFilterType = line["item_filter_type=".Length..].Trim();
                }
            }

            var fileName = Path.GetFileName(iniPath);
            if (fileName.StartsWith("wegame_", StringComparison.OrdinalIgnoreCase) &&
                itemFilter is null && itemFilterType is null)
            {
                return null;
            }

            bool isGameConfigIni = fileName.Contains("production", StringComparison.OrdinalIgnoreCase) &&
                                   fileName.Contains("Config", StringComparison.OrdinalIgnoreCase);

            if (!isGameConfigIni && itemFilter is null && itemFilterType is null)
            {
                return null;
            }

            bool pointsToWeGame = !string.IsNullOrWhiteSpace(itemFilter) &&
                                  itemFilter.Contains("WeGameFilters", StringComparison.OrdinalIgnoreCase);

            return new IniFilterInspection
            {
                IniFileName = fileName,
                FullPath = iniPath,
                ItemFilterValue = itemFilter,
                ItemFilterTypeValue = itemFilterType,
                PointsToWeGame = pointsToWeGame
            };
        }
        catch
        {
            return null;
        }
    }
}
