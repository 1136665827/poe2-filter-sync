using System.Globalization;
using System.Text.RegularExpressions;
using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class FilterPreviewService
{
    private sealed record SampleItem(
        string DisplayNameZh,
        string BaseType,
        string ItemClass,
        string Rarity,
        string Category,
        string DetailTag,
        int ItemLevel = 78,
        int DropLevel = 1,
        int WaystoneTier = 0,
        int StackSize = 1,
        int Quality = 0,
        int Sockets = 0,
        int GemLevel = 0,
        bool Corrupted = false);

    private sealed class FilterCondition
    {
        public string Key { get; init; } = string.Empty;
        public string Op { get; init; } = "=";
        public List<string> Values { get; init; } = new();
    }

    private sealed class FilterBlock
    {
        public int LineNumber { get; init; }
        public bool IsShow { get; init; }
        public string? Comment { get; init; }
        public bool HasContinue { get; set; }
        public List<FilterCondition> Conditions { get; } = new();
        public int? FontSize { get; set; }
        public string? TextColor { get; set; }
        public string? BackgroundColor { get; set; }
        public string? BorderColor { get; set; }
        public string? BeamColor { get; set; }
        public string? MinimapIcon { get; set; }
        public string? AlertSound { get; set; }
    }

    private static readonly List<SampleItem> SampleItems =
    [
        new("神圣石", "Divine Orb", "Stackable Currency", "Currency", "顶级通货", "S 级通货", ItemLevel: 80),
        new("崇高石", "Exalted Orb", "Stackable Currency", "Currency", "常用通货", "核心通货", ItemLevel: 80),
        new("混沌石", "Chaos Orb", "Stackable Currency", "Currency", "高阶通货", "B 级通货", ItemLevel: 80),
        new("机会石", "Orb of Chance", "Stackable Currency", "Currency", "高阶通货", "A 级通货", ItemLevel: 80),
        new("完美工匠石", "Perfect Jeweller's Orb", "Stackable Currency", "Currency", "顶级通货", "S 级通货", ItemLevel: 80),
        new("知识卷轴", "Scroll of Wisdom", "Stackable Currency", "Currency", "基础杂物", "低阶通货", ItemLevel: 80),
        new("金币 × 1500", "Gold", "Stackable Currency", "Currency", "金币堆叠", "1500 枚", StackSize: 1500),
        new("金币 × 80", "Gold", "Stackable Currency", "Currency", "金币堆叠", "80 枚小堆", StackSize: 80),
        new("T15 引路石", "Waystone (Tier 15)", "Waystones", "Normal", "异界地图", "15 阶", ItemLevel: 80, WaystoneTier: 15),
        new("T3 引路石", "Waystone (Tier 3)", "Waystones", "Normal", "异界地图", "3 阶", ItemLevel: 68, WaystoneTier: 3),
        new("暗金 · 重革腰带", "Heavy Belt", "Belts", "Unique", "暗金装备", "顶级底子暗金", ItemLevel: 78),
        new("暗金 · 毡帽", "Felt Cap", "Helmets", "Unique", "暗金装备", "常规暗金", ItemLevel: 72),
        new("未切割灵魂宝石 (20级)", "Uncut Spirit Gem", "Uncut Spirit Gems", "Currency", "技能宝石", "20 级", ItemLevel: 82, GemLevel: 20),
        new("完美钢铁符文", "Perfect Iron Rune", "Augment", "Currency", "镶嵌物", "高阶符文", ItemLevel: 80),
        new("普通钢铁符文", "Iron Rune", "Augment", "Currency", "镶嵌物", "普通符文", ItemLevel: 72),
        new("稀有 · 双子弓 (物等82)", "Gemini Bow", "Bows", "Rare", "稀有装备", "高物等热门底材", ItemLevel: 82, DropLevel: 78),
        new("稀有 · 铠甲背心 (物等72)", "Armoured Vest", "Body Armours", "Rare", "稀有装备", "普通过渡黄装", ItemLevel: 72, DropLevel: 45),
        new("魔法 · 铠甲背心", "Armoured Vest", "Body Armours", "Magic", "低阶装备", "普通蓝装", ItemLevel: 72, DropLevel: 45),
        new("普通 · 铠甲背心", "Armoured Vest", "Body Armours", "Normal", "低阶装备", "普通白装", ItemLevel: 72, DropLevel: 45)
    ];

    public FilterPreviewResponse Evaluate(string filterName, string sourceType, string filterContent, int areaLevel)
    {
        var clampedArea = Math.Clamp(areaLevel, 1, 85);
        var blocks = ParseBlocks(filterContent);
        var results = new List<FilterPreviewItemResult>(SampleItems.Count);

        foreach (var item in SampleItems)
        {
            results.Add(EvaluateItem(item, blocks, clampedArea));
        }

        return new FilterPreviewResponse
        {
            FilterName = filterName,
            SourceType = sourceType,
            AreaLevel = clampedArea,
            TotalRulesParsed = blocks.Count,
            Items = results
        };
    }

    private static FilterPreviewItemResult EvaluateItem(SampleItem item, List<FilterBlock> blocks, int areaLevel)
    {
        var (defText, defBg, defBorder) = GetDefaultColors(item.Rarity);
        int fontSize = 32;
        string textColor = defText;
        string bgColor = defBg;
        string borderColor = defBorder;
        string? beamColor = null;
        string? minimapIcon = null;
        string? alertSound = null;
        bool visible = true;
        int matchedLine = 0;
        string? matchedComment = null;

        foreach (var block in blocks)
        {
            if (!MatchesBlock(item, block, areaLevel)) continue;

            if (block.FontSize.HasValue) fontSize = block.FontSize.Value;
            if (block.TextColor is not null) textColor = block.TextColor;
            if (block.BackgroundColor is not null) bgColor = block.BackgroundColor;
            if (block.BorderColor is not null) borderColor = block.BorderColor;
            if (block.BeamColor is not null) beamColor = block.BeamColor == "NONE" ? null : block.BeamColor;
            if (block.MinimapIcon is not null) minimapIcon = block.MinimapIcon == "NONE" ? null : block.MinimapIcon;
            if (block.AlertSound is not null) alertSound = block.AlertSound == "NONE" ? null : block.AlertSound;

            visible = block.IsShow;
            matchedLine = block.LineNumber;
            matchedComment = block.Comment;

            if (!block.HasContinue)
            {
                break;
            }
        }

        return new FilterPreviewItemResult
        {
            DisplayNameZh = item.DisplayNameZh,
            BaseType = item.BaseType,
            ItemClass = item.ItemClass,
            Rarity = item.Rarity,
            Category = item.Category,
            DetailTag = item.DetailTag,
            Visible = visible,
            FontSize = Math.Clamp(fontSize, 18, 45),
            TextColor = textColor,
            BackgroundColor = bgColor,
            BorderColor = borderColor,
            BeamColor = beamColor,
            MinimapIcon = minimapIcon,
            AlertSound = alertSound,
            MatchedLine = matchedLine,
            MatchedComment = matchedComment
        };
    }

    private static bool MatchesBlock(SampleItem item, FilterBlock block, int areaLevel)
    {
        foreach (var cond in block.Conditions)
        {
            if (!EvaluateCondition(item, cond, areaLevel))
            {
                return false;
            }
        }
        return true;
    }

    private static bool EvaluateCondition(SampleItem item, FilterCondition cond, int areaLevel)
    {
        switch (cond.Key.ToUpperInvariant())
        {
            case "CLASS":
                return MatchStrings(item.ItemClass, cond.Op, cond.Values);
            case "BASETYPE":
                return MatchStrings(item.BaseType, cond.Op, cond.Values);
            case "RARITY":
                return MatchRarity(item.Rarity, cond.Op, cond.Values);
            case "AREALEVEL":
                return MatchNumber(areaLevel, cond.Op, cond.Values);
            case "ITEMLEVEL":
                return MatchNumber(item.ItemLevel, cond.Op, cond.Values);
            case "DROPLEVEL":
                return MatchNumber(item.DropLevel, cond.Op, cond.Values);
            case "WAYSTONETIER":
                return item.WaystoneTier > 0 && MatchNumber(item.WaystoneTier, cond.Op, cond.Values);
            case "STACKSIZE":
                return MatchNumber(item.StackSize, cond.Op, cond.Values);
            case "QUALITY":
                return MatchNumber(item.Quality, cond.Op, cond.Values);
            case "SOCKETS":
                return MatchNumber(item.Sockets, cond.Op, cond.Values);
            case "GEMLEVEL":
                return item.GemLevel > 0 && MatchNumber(item.GemLevel, cond.Op, cond.Values);
            case "CORRUPTED":
                return MatchBool(item.Corrupted, cond.Op, cond.Values);
            case "MIRRORED":
            case "IDENTIFIED":
            case "FRACTUREDITEM":
            case "SYNTHESISEDITEM":
            case "SHAPEDMAP":
            case "ELDERMAP":
            case "REPLICA":
            case "ANYENCHANTMENT":
            case "FOULBORN":
                return MatchBool(false, cond.Op, cond.Values);
            case "HASEXPLICITMOD":
            case "LINKEDSOCKETS":
            case "CORRUPTEDMODS":
            case "ENCHANTMENTPASSIVENUM":
                return false;
            default:
                return false;
        }
    }

    private static bool MatchStrings(string actual, string op, List<string> values)
    {
        bool exactOnly = op == "==" || op == "!==";
        bool negate = op == "!=" || op == "!==";

        bool matched = values.Any(v =>
            exactOnly
                ? string.Equals(actual, v, StringComparison.OrdinalIgnoreCase)
                : actual.Contains(v, StringComparison.OrdinalIgnoreCase));

        return negate ? !matched : matched;
    }

    private static bool MatchRarity(string actualRarity, string op, List<string> values)
    {
        int actualRank = RarityToRank(actualRarity);
        if (actualRank < 0)
        {
            return false;
        }

        if (op == "=" || op == "==" || op == "!=" || op == "!==")
        {
            bool anyMatch = values.Any(v => RarityToRank(v) == actualRank);
            return (op == "!=" || op == "!==") ? !anyMatch : anyMatch;
        }

        if (values.Count == 0) return false;
        int target = RarityToRank(values[0]);
        if (target < 0) return false;

        return op switch
        {
            ">=" => actualRank >= target,
            "<=" => actualRank <= target,
            ">" => actualRank > target,
            "<" => actualRank < target,
            _ => actualRank == target
        };
    }

    private static int RarityToRank(string rarity) => rarity.ToUpperInvariant() switch
    {
        "NORMAL" => 0,
        "MAGIC" => 1,
        "RARE" => 2,
        "UNIQUE" => 3,
        _ => -1
    };

    private static bool MatchNumber(int actual, string op, List<string> values)
    {
        if (values.Count == 0 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int target))
        {
            return false;
        }

        return op switch
        {
            "==" or "=" => values.Any(v => int.TryParse(v, out int n) && actual == n),
            "!=" or "!==" => values.All(v => !int.TryParse(v, out int n) || actual != n),
            ">=" => actual >= target,
            "<=" => actual <= target,
            ">" => actual > target,
            "<" => actual < target,
            _ => actual == target
        };
    }

    private static bool MatchBool(bool actual, string op, List<string> values)
    {
        if (values.Count == 0) return false;
        bool target = values[0].Equals("True", StringComparison.OrdinalIgnoreCase);
        bool negate = op == "!=" || op == "!==";
        bool res = actual == target;
        return negate ? !res : res;
    }

    private static List<FilterBlock> ParseBlocks(string content)
    {
        var blocks = new List<FilterBlock>();
        FilterBlock? current = null;

        using var reader = new StringReader(content);
        int lineNum = 0;
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            lineNum++;
            var withoutComment = StripInlineComment(rawLine, out var inlineComment);
            var trimmed = withoutComment.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (Regex.IsMatch(trimmed, @"^(Show|Hide)\b", RegexOptions.IgnoreCase))
            {
                bool isShow = trimmed.StartsWith("Show", StringComparison.OrdinalIgnoreCase);
                current = new FilterBlock
                {
                    LineNumber = lineNum,
                    IsShow = isShow,
                    Comment = inlineComment
                };
                blocks.Add(current);
                continue;
            }

            if (current is null) continue;

            if (trimmed.Equals("Continue", StringComparison.OrdinalIgnoreCase))
            {
                current.HasContinue = true;
                continue;
            }

            var tokens = Tokenize(trimmed);
            if (tokens.Count == 0) continue;

            var key = tokens[0];
            switch (key.ToUpperInvariant())
            {
                case "SETFONTSIZE" when tokens.Count >= 2 && int.TryParse(tokens[1], out int fs):
                    current.FontSize = fs;
                    break;
                case "SETTEXTCOLOR":
                    current.TextColor = ParseRgba(tokens, 1);
                    break;
                case "SETBACKGROUNDCOLOR":
                    current.BackgroundColor = ParseRgba(tokens, 1);
                    break;
                case "SETBORDERCOLOR":
                    current.BorderColor = ParseRgba(tokens, 1);
                    break;
                case "PLAYEFFECT":
                    current.BeamColor = tokens.Count >= 2 && !tokens[1].Equals("None", StringComparison.OrdinalIgnoreCase)
                        ? string.Join(" ", tokens.Skip(1))
                        : "NONE";
                    break;
                case "MINIMAPICON":
                    current.MinimapIcon = tokens.Count >= 2 && !tokens[1].Equals("-1", StringComparison.OrdinalIgnoreCase)
                        ? string.Join(" ", tokens.Skip(1))
                        : "NONE";
                    break;
                case "PLAYALERTSOUND":
                case "PLAYALERTSOUNDPOSITIONAL":
                case "CUSTOMALERTSOUND":
                case "CUSTOMALERTSOUNDOPTIONAL":
                    current.AlertSound = tokens.Count >= 2 && !tokens[1].Equals("None", StringComparison.OrdinalIgnoreCase)
                        ? $"{key} {string.Join(" ", tokens.Skip(1))}"
                        : "NONE";
                    break;
                case "DISABLEDROPSOUND":
                    current.AlertSound = "NONE";
                    break;
                default:
                    if (tokens.Count >= 2)
                    {
                        string op = "=";
                        int valStart = 1;
                        if (tokens[1] is "==" or "=" or "!=" or "!==" or ">=" or "<=" or ">" or "<")
                        {
                            op = tokens[1];
                            valStart = 2;
                        }
                        if (valStart < tokens.Count)
                        {
                            current.Conditions.Add(new FilterCondition
                            {
                                Key = key,
                                Op = op,
                                Values = tokens.Skip(valStart).ToList()
                            });
                        }
                    }
                    break;
            }
        }

        return blocks;
    }

    private static string? ParseRgba(List<string> tokens, int start)
    {
        if (tokens.Count < start + 3) return null;
        if (!int.TryParse(tokens[start], out int r) ||
            !int.TryParse(tokens[start + 1], out int g) ||
            !int.TryParse(tokens[start + 2], out int b))
        {
            return null;
        }
        int a = 255;
        if (tokens.Count >= start + 4 && int.TryParse(tokens[start + 3], out int parsedA))
        {
            a = Math.Clamp(parsedA, 0, 255);
        }
        var alphaStr = (a / 255.0).ToString("0.##", CultureInfo.InvariantCulture);
        return $"rgba({Math.Clamp(r, 0, 255)}, {Math.Clamp(g, 0, 255)}, {Math.Clamp(b, 0, 255)}, {alphaStr})";
    }

    private static string StripInlineComment(string line, out string? comment)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (line[i] == '#' && !inQuotes)
            {
                comment = line[(i + 1)..].Trim();
                return line[..i];
            }
        }
        comment = null;
        return line;
    }

    private static List<string> Tokenize(string input)
    {
        var list = new List<string>();
        int i = 0;
        while (i < input.Length)
        {
            while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
            if (i >= input.Length) break;

            if (input[i] == '"')
            {
                i++;
                int start = i;
                while (i < input.Length && input[i] != '"') i++;
                list.Add(input[start..i]);
                if (i < input.Length && input[i] == '"') i++;
            }
            else
            {
                int start = i;
                while (i < input.Length && !char.IsWhiteSpace(input[i]) && input[i] != '"') i++;
                list.Add(input[start..i]);
            }
        }
        return list;
    }

    private static (string Text, string Bg, string Border) GetDefaultColors(string rarity) =>
        rarity.ToUpperInvariant() switch
        {
            "CURRENCY" => ("rgba(170, 158, 130, 1)", "rgba(0, 0, 0, 0.8)", "rgba(170, 158, 130, 0.65)"),
            "UNIQUE" => ("rgba(175, 96, 37, 1)", "rgba(0, 0, 0, 0.8)", "rgba(175, 96, 37, 0.75)"),
            "RARE" => ("rgba(255, 255, 119, 1)", "rgba(0, 0, 0, 0.8)", "rgba(255, 255, 119, 0.65)"),
            "MAGIC" => ("rgba(136, 136, 255, 1)", "rgba(0, 0, 0, 0.8)", "rgba(136, 136, 255, 0.65)"),
            _ => ("rgba(200, 200, 200, 1)", "rgba(0, 0, 0, 0.8)", "rgba(140, 140, 140, 0.55)")
        };
}
