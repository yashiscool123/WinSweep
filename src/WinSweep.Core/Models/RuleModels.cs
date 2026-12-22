using WinSweep.Core.Utilities;

namespace WinSweep.Core.Models;

public enum PathRuleType
{
    Directory,
    Files,
    AiCache,
    AiHistory,
    Drivers,
    Installers,
    Dism,
    Leftovers
}

public enum RegistryRuleType
{
    Key,
    Values,
    StaleAppPaths,
    OrphanUninstall,
    StaleMuiCache,
    OrphanSoftware,
    StalePathValues,
    StaleExeKeys,
    StaleRun
}

public enum LeftoverScope
{
    Any,
    Folder,
    Registry
}

public enum LeftoverAction
{
    Protect,
    Candidate
}

public sealed class PathRule
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public PathRuleType Type { get; set; }
    public string Target { get; set; } = "";
    public RiskLevel Risk { get; set; }
    public bool DefaultOn { get; set; }
    public int MinAgeHours { get; set; }
    public bool DeleteRoot { get; set; }
    public int MaxDepth { get; set; }
    public string Description { get; set; } = "";
    /// <summary>Optional browser name for rows from browser-rules.tsv.</summary>
    public string Browser { get; set; } = "";

    /// <summary>Sign-in, license and key rules are never selected by default, even if their risk or DefaultOn is edited.</summary>
    public bool DefaultSelected => !Categories.IsSensitive(Category) && Risk == RiskLevel.Safe && DefaultOn;
    public string RiskLabel => Risk switch { RiskLevel.Safe => "Safe", RiskLevel.Review => "Review", _ => "Caution" };
    public string TypeLabel => Type switch
    {
        PathRuleType.Directory => "Directory",
        PathRuleType.Files => "Files",
        PathRuleType.AiCache => "AI discovery",
        PathRuleType.AiHistory => "AI discovery",
        PathRuleType.Drivers => "Drivers",
        PathRuleType.Installers => "Installers",
        PathRuleType.Dism => "DISM action",
        PathRuleType.Leftovers => "Leftover scan",
        _ => Type.ToString()
    };
}

public sealed class RegistryRule
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public RegistryRuleType Type { get; set; }
    public string Path { get; set; } = "";
    public RiskLevel Risk { get; set; }
    public bool DefaultOn { get; set; }
    public string ProtectedValues { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>Sign-in, license and key rules are never selected by default, even if their risk or DefaultOn is edited.</summary>
    public bool DefaultSelected => !Categories.IsSensitive(Category) && Risk == RiskLevel.Safe && DefaultOn;
    public string RiskLabel => Risk switch { RiskLevel.Safe => "Safe", RiskLevel.Review => "Review", _ => "Caution" };
    public string TypeLabel => Type switch
    {
        RegistryRuleType.Key => "Key + subkeys",
        RegistryRuleType.Values => "Values",
        RegistryRuleType.StaleAppPaths => "Stale App Paths",
        RegistryRuleType.OrphanUninstall => "Orphaned uninstall",
        RegistryRuleType.StaleMuiCache => "Stale MuiCache",
        RegistryRuleType.OrphanSoftware => "Uninstalled app keys",
        RegistryRuleType.StalePathValues => "Stale path values",
        RegistryRuleType.StaleExeKeys => "Stale program keys",
        RegistryRuleType.StaleRun => "Stale startup values",
        _ => Type.ToString()
    };
}

/// <summary>A protect or candidate rule from leftover-rules.tsv.</summary>
public sealed class LeftoverRule
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public LeftoverScope Scope { get; set; } = LeftoverScope.Any;
    public LeftoverAction Action { get; set; } = LeftoverAction.Candidate;
    public string Owner { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class InstallerAlias
{
    public string FileAlias { get; set; } = "";
    public string InstalledName { get; set; } = "";
}

public sealed class RuleSet
{
    public List<PathRule> PathRules { get; set; } = new();
    public List<PathRule> BrowserRules { get; set; } = new();
    public List<RegistryRule> RegistryRules { get; set; } = new();
    public List<LeftoverRule> LeftoverRules { get; set; } = new();
    public List<InstallerAlias> Aliases { get; set; } = new();
    public List<string> AiKeywords { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public string RulesDir { get; set; } = "";
}

public static class RuleFiles
{
    public const string PathRules = "cleanup-rules.tsv";
    public const string RegistryRules = "registry-rules.tsv";
    public const string BrowserRules = "browser-rules.tsv";
    public const string LeftoverRules = "leftover-rules.tsv";
    public const string Aliases = "installer-aliases.tsv";
    public const string AiKeywords = "ai-keywords.txt";

    public static readonly string[] All = { PathRules, RegistryRules, BrowserRules, LeftoverRules, Aliases, AiKeywords };
}
