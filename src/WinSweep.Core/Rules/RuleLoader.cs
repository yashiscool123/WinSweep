using System.Globalization;
using WinSweep.Core.Models;

namespace WinSweep.Core.Rules;

public static class RuleLoader
{
    public static RuleSet Load(string rulesDir)
    {
        var set = new RuleSet { RulesDir = rulesDir };
        set.PathRules = LoadPathRules(Path.Combine(rulesDir, RuleFiles.PathRules), set.Warnings);
        set.BrowserRules = LoadPathRules(Path.Combine(rulesDir, RuleFiles.BrowserRules), set.Warnings);
        set.RegistryRules = LoadRegistryRules(Path.Combine(rulesDir, RuleFiles.RegistryRules), set.Warnings);
        set.LeftoverRules = LoadLeftoverRules(Path.Combine(rulesDir, RuleFiles.LeftoverRules), set.Warnings);
        set.Aliases = LoadAliases(Path.Combine(rulesDir, RuleFiles.Aliases), set.Warnings);
        set.AiKeywords = LoadKeywords(Path.Combine(rulesDir, RuleFiles.AiKeywords), set.Warnings);

        // Auto-compact in memory: duplicate ids are dropped and repeated targets collapse.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        set.PathRules = KeepUniqueIds(set.PathRules, "p:", seen, set.Warnings, isBrowser: false);
        set.BrowserRules = KeepUniqueIds(set.BrowserRules, "p:", seen, set.Warnings, isBrowser: true);
        var registry = new List<RegistryRule>();
        foreach (var rule in set.RegistryRules)
        {
            if (seen.Add("r:" + rule.Id)) registry.Add(rule);
            else set.Warnings.Add($"Duplicate registry rule id '{rule.Id}' was ignored.");
        }
        set.RegistryRules = registry;
        var leftover = new List<LeftoverRule>();
        foreach (var rule in set.LeftoverRules)
        {
            if (seen.Add("l:" + rule.Id)) leftover.Add(rule);
            else set.Warnings.Add($"Duplicate leftover rule id '{rule.Id}' was ignored.");
        }
        set.LeftoverRules = leftover;
        return set;
    }

    private static List<PathRule> KeepUniqueIds(List<PathRule> rules, string prefix, HashSet<string> seen, List<string> warnings, bool isBrowser)
    {
        var result = new List<PathRule>();
        foreach (var rule in rules)
        {
            if (!seen.Add(prefix + rule.Id))
            {
                warnings.Add($"Duplicate {(isBrowser ? "browser " : "")}path rule id '{rule.Id}' was ignored.");
                continue;
            }
            if (isBrowser) rule.Category = Categories.BrowserCleaning;
            result.Add(rule);
        }
        return result;
    }

    public static string DedupeTargets(string targets)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var part in (targets ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (seen.Add(part)) list.Add(part);
        }
        return string.Join(';', list);
    }

    public static List<PathRule> LoadPathRules(string file, List<string> warnings)
    {
        var result = new List<PathRule>();
        foreach (var row in ReadTsv(file, warnings, out var line))
        {
            var rule = new PathRule();
            try
            {
                rule.Id = Get(row, "Id");
                rule.Category = Get(row, "Category");
                rule.Name = Get(row, "Name");
                rule.Type = ParseEnum<PathRuleType>(Get(row, "Type"));
                rule.Target = DedupeTargets(Get(row, "Target"));
                rule.Risk = ParseRisk(Get(row, "Risk"));
                rule.DefaultOn = ParseBool(Get(row, "DefaultOn"));
                rule.MinAgeHours = ParseInt(Get(row, "MinAgeHours"));
                rule.DeleteRoot = ParseBool(Get(row, "DeleteRoot"));
                rule.MaxDepth = ParseInt(Get(row, "MaxDepth"));
                rule.Description = Get(row, "Description");
                rule.Browser = GetOptional(row, "Browser");

                if (string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.Category) || string.IsNullOrWhiteSpace(rule.Name))
                    throw new FormatException("Id, Category and Name are required.");

                result.Add(rule);
            }
            catch (Exception ex)
            {
                warnings.Add($"{Path.GetFileName(file)} line {line}: {ex.Message}");
            }
        }
        return result;
    }

    public static List<LeftoverRule> LoadLeftoverRules(string file, List<string> warnings)
    {
        var result = new List<LeftoverRule>();
        foreach (var row in ReadTsv(file, warnings, out var line))
        {
            try
            {
                var rule = new LeftoverRule
                {
                    Id = Get(row, "Id"),
                    Name = Get(row, "Name"),
                    Scope = ParseEnum<LeftoverScope>(Get(row, "Scope")),
                    Action = ParseEnum<LeftoverAction>(Get(row, "Action")),
                    Owner = GetOptional(row, "Owner"),
                    Description = GetOptional(row, "Description")
                };
                if (string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.Name))
                    throw new FormatException("Id and Name are required.");
                result.Add(rule);
            }
            catch (Exception ex)
            {
                warnings.Add($"{Path.GetFileName(file)} line {line}: {ex.Message}");
            }
        }
        return result;
    }

    public static List<RegistryRule> LoadRegistryRules(string file, List<string> warnings)
    {
        var result = new List<RegistryRule>();
        foreach (var row in ReadTsv(file, warnings, out var line))
        {
            try
            {
                var rule = new RegistryRule
                {
                    Id = Get(row, "Id"),
                    Category = Get(row, "Category"),
                    Name = Get(row, "Name"),
                    Type = ParseEnum<RegistryRuleType>(Get(row, "Type")),
                    Path = Get(row, "Path"),
                    Risk = ParseRisk(Get(row, "Risk")),
                    DefaultOn = ParseBool(Get(row, "DefaultOn")),
                    ProtectedValues = GetOptional(row, "ProtectedValues"),
                    Description = Get(row, "Description")
                };
                if (string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.Path) || string.IsNullOrWhiteSpace(rule.Name))
                    throw new FormatException("Id, Name and Path are required.");
                result.Add(rule);
            }
            catch (Exception ex)
            {
                warnings.Add($"{Path.GetFileName(file)} line {line}: {ex.Message}");
            }
        }
        return result;
    }

    public static List<InstallerAlias> LoadAliases(string file, List<string> warnings)
    {
        var result = new List<InstallerAlias>();
        foreach (var row in ReadTsv(file, warnings, out var line))
        {
            var alias = Get(row, "FileAlias").Trim();
            var name = Get(row, "InstalledName").Trim();
            if (alias.Length == 0 || name.Length == 0)
            {
                warnings.Add($"{Path.GetFileName(file)} line {line}: alias and installed name are required.");
                continue;
            }
            if (result.Any(a => a.FileAlias.Equals(alias, StringComparison.OrdinalIgnoreCase) && a.InstalledName.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new InstallerAlias { FileAlias = alias, InstalledName = name });
        }
        return result;
    }

    public static List<string> LoadKeywords(string file, List<string> warnings)
    {
        var result = new List<string>();
        if (!File.Exists(file))
        {
            warnings.Add($"{Path.GetFileName(file)} is missing.");
            return result;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in File.ReadLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            // Allow an optional second column with notes.
            var keyword = line.Split('\t')[0].Trim();
            if (keyword.Length > 0 && seen.Add(keyword)) result.Add(keyword);
        }
        return result;
    }

    private static IEnumerable<Dictionary<string, string>> ReadTsv(string file, List<string> warnings, out int currentLine)
    {
        var rows = new List<Dictionary<string, string>>();
        currentLine = 0;
        if (!File.Exists(file))
        {
            warnings.Add($"{Path.GetFileName(file)} is missing.");
            return rows;
        }

        string[]? header = null;
        int lineNo = 0;
        foreach (var raw in File.ReadLines(file))
        {
            lineNo++;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (raw.TrimStart().StartsWith('#')) continue;
            var columns = raw.Split('\t');
            if (header == null)
            {
                header = columns.Select(c => c.Trim()).ToArray();
                continue;
            }
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++)
                row[header[i]] = i < columns.Length ? columns[i].Trim() : "";
            // Remember the source line for error messages.
            row["__line"] = lineNo.ToString(CultureInfo.InvariantCulture);
            rows.Add(row);
        }
        currentLine = lineNo;
        return rows;
    }

    private static string Get(Dictionary<string, string> row, string key)
    {
        if (!row.TryGetValue(key, out var value))
            throw new FormatException($"Column '{key}' is missing.");
        return value;
    }

    private static string GetOptional(Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) ? value : "";

    private static RiskLevel ParseRisk(string value) => value.Trim().ToLowerInvariant() switch
    {
        "safe" or "low" => RiskLevel.Safe,
        "review" or "medium" or "moderate" => RiskLevel.Review,
        "caution" or "high" => RiskLevel.Caution,
        _ => throw new FormatException($"Unknown risk '{value}'.")
    };

    private static bool ParseBool(string value) => value.Trim().ToLowerInvariant() switch
    {
        "true" or "1" or "yes" or "y" => true,
        "false" or "0" or "no" or "n" or "" => false,
        _ => throw new FormatException($"Unknown true/false value '{value}'.")
    };

    private static int ParseInt(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0;
        if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < 0)
            throw new FormatException($"Expected a non-negative number, got '{value}'.");
        return n;
    }

    private static T ParseEnum<T>(string value) where T : struct, Enum
    {
        if (!Enum.TryParse<T>(value.Trim(), ignoreCase: true, out var result))
            throw new FormatException($"Unknown type '{value}'.");
        return result;
    }
}
