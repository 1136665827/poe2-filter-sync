using System.Text.RegularExpressions;
using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public static class FilterCatalogHelper
{
    private static readonly (string Pattern, int Order, string Key, string Label, string Desc, string Rec, bool Recommended)[] StrictnessRules =
    {
        (@"6[\s_-]*UBER[\s_-]*PLUS", 6, "6-uber-plus", "6 档 · 极度严格",
            "极致速刷/顶级打宝专用。隐藏几乎所有普通底材、低阶通货与绝大多数稀有装备，只保留顶级通货、极少数高价值底材与稀有暗金。",
            "极限高投入终局速刷", false),
        (@"5[\s_-]*UBER", 5, "5-uber", "5 档 · 终极严格",
            "终局高掉率刷图专用。大幅屏蔽常规稀有装备与低阶通货，画面非常干净，仅显示高价值通货、优质高物等底材和重要暗金。",
            "终局高投入异界刷图", false),
        (@"4[\s_-]*VERY[\s_-]*STRICT", 4, "4-very-strict", "4 档 · 非常严格",
            "中后期异界常用。隐藏大部分低价值通货和普通稀有装备，显著提升刷图流畅度。",
            "异界中后期常规推进", false),
        (@"3[\s_-]*STRICT", 3, "3-strict", "3 档 · 严格",
            "进入异界后的主力选择。自动屏蔽垃圾底材与低阶杂物，保留主流通货、较强底材与全部有价值掉落。",
            "异界初期～中期推荐", false),
        (@"2[\s_-]*SEMI[\s_-]*STRICT", 2, "2-semi-strict", "2 档 · 半严格",
            "官方作者最推荐的通用入门档位。屏蔽明显无用的垃圾白装，但保留开荒升级装备、常用通货和实用底材。",
            "新手 / 剧情通关 / 刚进异界首选", true),
        (@"1[\s_-]*REGULAR", 1, "1-regular", "1 档 · 常规",
            "显示绝大多数掉落物与装备底材，仅隐藏最基础的极低价值杂物，适合喜欢自己挑底材的玩家。",
            "剧情开荒 / 精细拾取", false),
        (@"0[\s_-]*SOFT", 0, "0-soft", "0 档 · 极宽松",
            "几乎展示所有地面掉落，屏幕会非常拥挤，仅适合极早期开荒或自强模式需要大量基础材料时使用。",
            "极早期开荒 / 特殊需求", false)
    };

    private static readonly (string Token, string Name, string Label, string Desc)[] StyleRules =
    {
        ("DARKMODE", "DarkMode", "暗黑护眼主题", "深色背景与柔和对比度，长时间刷图更护眼，不影响过滤规则本身。"),
        ("ZEN", "Zen", "极简禅意主题", "NeverSink 推出的极简视觉主题，减少刺眼高亮与视觉疲劳，排版更清爽。"),
        ("AZURITE", "Azurite", "蓝晶配色主题", "以深蓝与青色为主色调的高对比主题。"),
        ("CRIMSON", "Crimson", "猩红配色主题", "以红黑与暖金为主色调的视觉风格。"),
        ("VAAL", "Vaal", "瓦尔配色主题", "偏向红紫与暗金的瓦尔风格配色。"),
        ("VELVET", "Velvet", "丝绒配色主题", "柔和深紫与暗调点缀的视觉方案。"),
        ("COBALT", "Cobalt", "钴蓝配色主题", "以冷蓝与银白为主的清爽风格。"),
        ("AURA", "Aura", "光环高亮主题", "强调光柱与边框层次的明亮配色风格。"),
        ("MYTHIC", "Mythic", "神话配色主题", "偏向暗金与高饱和度的史诗感配色。"),
        ("SLICK", "Slick", "流光配色主题", "现代感较强的紧凑高亮配色。"),
        ("CUSTOMSOUNDS", "CustomSounds", "自定义音效版", "专为搭配外部自定义音效文件准备的版本（同步时本工具会自动复制仓库内音频；如缺失音频建议在下方开启安全音效模式）。"),
        ("DEPRECATED", "Deprecated", "旧版归档（不推荐）", "作者标记为已废弃的历史兼容文件，正常游玩请勿选择此目录。")
    };

    public static RemoteFilterInfo ClassifyFilter(string repoPath, string content, long sizeBytes)
    {
        var normalizedPath = repoPath.Replace('\\', '/').TrimStart('/');
        var fileName = Path.GetFileName(normalizedPath);
        var upperFull = normalizedPath.ToUpperInvariant();

        int strictOrder = 99;
        string strictKey = "other";
        string strictLabel = "特殊 / 附加配置";
        string strictDesc = "仓库中的特殊用途或自定义扩展过滤文件。";
        string recFor = "按需选用";
        bool isRec = false;

        foreach (var rule in StrictnessRules)
        {
            if (Regex.IsMatch(upperFull, rule.Pattern, RegexOptions.IgnoreCase))
            {
                strictOrder = rule.Order;
                strictKey = rule.Key;
                strictLabel = rule.Label;
                strictDesc = rule.Desc;
                recFor = rule.Rec;
                isRec = rule.Recommended;
                break;
            }
        }

        string styleName = "Default";
        string styleLabel = "经典默认配色";
        string styleDesc = "NeverSink 经典标准配色与提示风格，辨识度高、生态教程最通用。";

        var dirPart = Path.GetDirectoryName(normalizedPath)?.Replace('\\', '/') ?? string.Empty;
        var styleSearchText = (dirPart + "/" + fileName).ToUpperInvariant();

        foreach (var s in StyleRules)
        {
            if (styleSearchText.Contains(s.Token, StringComparison.OrdinalIgnoreCase))
            {
                styleName = s.Name;
                styleLabel = s.Label;
                styleDesc = s.Desc;
                break;
            }
        }

        // If the file sits inside a subfolder and no known style matched, derive style from folder name
        if (styleName == "Default" && !string.IsNullOrWhiteSpace(dirPart))
        {
            var lastFolder = dirPart.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (!string.IsNullOrWhiteSpace(lastFolder))
            {
                var cleanedFolder = Regex.Replace(lastFolder, @"^\(STYLE\)\s*", "", RegexOptions.IgnoreCase).Trim();
                if (!string.IsNullOrWhiteSpace(cleanedFolder) &&
                    !cleanedFolder.Contains("ADDITIONAL", StringComparison.OrdinalIgnoreCase))
                {
                    styleName = cleanedFolder;
                    styleLabel = $"{cleanedFolder} (风格变体)";
                    styleDesc = $"来自仓库目录 `{dirPart}` 的视觉风格变体，过滤逻辑与对应严格度一致。";
                }
            }
        }

        string outputFileName = fileName;
        if (!string.IsNullOrWhiteSpace(dirPart) &&
            !fileName.Contains(styleName, StringComparison.OrdinalIgnoreCase) &&
            styleName != "Default")
        {
            outputFileName = $"[{SanitizeFileToken(styleName)}] {fileName}";
        }
        else if (!string.IsNullOrWhiteSpace(dirPart) && styleName == "Default")
        {
            var tag = SanitizeFileToken(dirPart.Replace("/", "_"));
            if (!string.IsNullOrWhiteSpace(tag))
            {
                outputFileName = $"[{tag}] {fileName}";
            }
        }

        var (headerVersion, headerType) = ExtractHeaderMetadata(content);
        var repoFolder = string.IsNullOrWhiteSpace(dirPart) ? "ROOT" : dirPart;
        var repoFolderLabel = string.IsNullOrWhiteSpace(dirPart)
            ? "根目录（经典默认风格）"
            : $"{styleLabel} · 仓库文件夹：{dirPart}";

        return new RemoteFilterInfo
        {
            RepoPath = normalizedPath,
            RepoFolder = repoFolder,
            RepoFolderLabel = repoFolderLabel,
            OutputFileName = outputFileName,
            StrictnessOrder = strictOrder,
            StrictnessKey = strictKey,
            StrictnessLabel = strictLabel,
            StrictnessDescription = strictDesc,
            RecommendedFor = recFor,
            StyleName = styleName,
            StyleLabel = styleLabel,
            StyleDescription = styleDesc,
            SizeBytes = sizeBytes,
            HeaderVersion = headerVersion,
            HeaderType = headerType,
            IsRecommended = isRec && styleName == "Default"
        };
    }

    public static (string? Version, string? Type) ExtractHeaderMetadata(string content)
    {
        string? version = null;
        string? type = null;

        using var reader = new StringReader(content);
        for (int i = 0; i < 40; i++)
        {
            var line = reader.ReadLine();
            if (line is null) break;
            var trimmed = line.Trim();
            if (!trimmed.StartsWith('#')) continue;

            var verMatch = Regex.Match(trimmed, @"^#\s*VERSION\s*:\s*(.+)$", RegexOptions.IgnoreCase);
            if (verMatch.Success)
            {
                version = verMatch.Groups[1].Value.Trim();
            }

            var typeMatch = Regex.Match(trimmed, @"^#\s*TYPE\s*:\s*(.+)$", RegexOptions.IgnoreCase);
            if (typeMatch.Success)
            {
                type = typeMatch.Groups[1].Value.Trim();
            }
        }

        return (version, type);
    }

    public static string MakeCustomSoundsSafe(string content)
    {
        // Convert CustomAlertSound -> CustomAlertSoundOptional so PoE2 never fails to load if .mp3 is absent
        return Regex.Replace(
            content,
            @"^([ \t]*)CustomAlertSound\b(?!Optional)",
            "$1CustomAlertSoundOptional",
            RegexOptions.Multiline);
    }

    private static string SanitizeFileToken(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return cleaned.Length > 32 ? cleaned[..32] : cleaned;
    }
}
