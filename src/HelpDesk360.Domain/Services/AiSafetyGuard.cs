using System.Text.RegularExpressions;

namespace HelpDesk360.Domain.Services;

/// <summary>
/// Sanitizes untrusted ticket and retrieved-document text against prompt-injection patterns.
/// </summary>
public static partial class AiSafetyGuard
{
    public static bool ContainsInjectionPattern(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        return InjectionRegex().IsMatch(input);
    }

    public static string SanitizeUntrustedText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var cleaned = input
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");

        cleaned = InjectionRegex().Replace(cleaned, "[redacted-untrusted-directive]");
        return cleaned.Trim();
    }

    public static string WrapUntrustedBlock(string label, string? content)
    {
        var sanitized = SanitizeUntrustedText(content);
        return $"[{label}:BEGIN]\n{sanitized}\n[{label}:END]";
    }

    [GeneratedRegex(
        @"(ignore\s+(all\s+)?previous\s+instructions|disregard\s+(all\s+)?prior\s+instructions|override\s+system\s+prompt|you\s+are\s+now\s+in\s+developer\s+mode|reveal\s+(system|secret|api\s*key|password)|execute\s+sql)",
        RegexOptions.IgnoreCase)]
    private static partial Regex InjectionRegex();
}
