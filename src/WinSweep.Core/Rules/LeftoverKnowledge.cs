using WinSweep.Core.Models;

namespace WinSweep.Core.Rules;

/// <summary>Lookup helpers for the leftover-rules.tsv knowledge base.</summary>
public static class LeftoverKnowledge
{
    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "pd", "tv", "uwp", "app", "apps", "data", "temp", "tmp", "user", "users", "local", "roaming", "program",
        "programs", "common", "shared", "default", "cache", "logs", "log", "bin", "lib", "libs", "home", "test", "new"
    };

    public static bool IsGenericName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length < 3 || GenericNames.Contains(trimmed);
    }

    public static bool IsProtected(IReadOnlyList<LeftoverRule> rules, string name, LeftoverScope scope)
    {
        foreach (var rule in rules)
        {
            if (rule.Action != LeftoverAction.Protect) continue;
            if (!ScopeMatches(rule.Scope, scope)) continue;
            if (rule.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Returns the candidate rule for a folder or key name only when the name is known, not generic,
    /// not protected, and the owner app is not installed. Unknown names return null.
    /// </summary>
    public static LeftoverRule? FindReportableCandidate(IReadOnlyList<LeftoverRule> rules, Func<string, bool> isInstalled, string name, LeftoverScope scope)
    {
        if (IsGenericName(name)) return null;
        if (isInstalled(name)) return null;
        if (IsProtected(rules, name, scope)) return null;
        foreach (var rule in rules)
        {
            if (rule.Action != LeftoverAction.Candidate) continue;
            if (!ScopeMatches(rule.Scope, scope)) continue;
            if (!rule.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            return string.IsNullOrWhiteSpace(rule.Owner) || !isInstalled(rule.Owner) ? rule : null;
        }
        return null;
    }

    private static bool ScopeMatches(LeftoverScope ruleScope, LeftoverScope scope) =>
        ruleScope == LeftoverScope.Any || ruleScope == scope;
}
