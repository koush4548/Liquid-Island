using System.Text.RegularExpressions;
using System.Windows;

namespace LiquidIsland.Helpers;

/// <summary>
/// Filters likely-sensitive clipboard entries (password managers, API tokens, JWTs, private keys, card numbers).
/// </summary>
public static partial class SensitiveDataFilter
{
    private static readonly string[] ExcludedClipboardFormats =
    [
        "ExcludeClipboardContentFromMonitorProcessing",
        "CanIncludeInClipboardHistory",
        "Clipboard Viewer Ignore"
    ];

    public static bool HasExcludedClipboardMetadata()
    {
        try
        {
            foreach (string format in ExcludedClipboardFormats)
            {
                if (Clipboard.ContainsData(format))
                    return true;
            }
        }
        catch
        {
            // Ignore clipboard lock contention
        }
        return false;
    }

    public static bool LooksSensitive(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;

        string trimmed = text.Trim();

        // Private keys & certificates
        if (trimmed.Contains("-----BEGIN", StringComparison.OrdinalIgnoreCase) &&
            trimmed.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase))
            return true;

        // JWT tokens (three base64url segments)
        if (JwtRegex().IsMatch(trimmed))
            return true;

        // Common API key prefixes (AWS, OpenAI, GitHub, Stripe, Google, Slack)
        if (ApiKeyPrefixRegex().IsMatch(trimmed))
            return true;

        // Credit/debit card patterns (13-19 digits with optional spaces/dashes passing Luhn check)
        if (CardCandidateRegex().IsMatch(trimmed))
        {
            string digits = new(trimmed.Where(char.IsDigit).ToArray());
            if (digits.Length is >= 13 and <= 19 && PassesLuhn(digits))
                return true;
        }

        // Single-token high-entropy password/secret heuristic (no whitespace, 12..64 chars, mixed classes)
        if (!trimmed.Any(char.IsWhiteSpace) && trimmed.Length is >= 12 and <= 64)
        {
            bool hasUpper = trimmed.Any(char.IsUpper);
            bool hasLower = trimmed.Any(char.IsLower);
            bool hasDigit = trimmed.Any(char.IsDigit);
            bool hasSymbol = trimmed.Any(c => !char.IsLetterOrDigit(c));
            int classes = (hasUpper ? 1 : 0) + (hasLower ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSymbol ? 1 : 0);

            if (classes >= 3 && !trimmed.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !trimmed.Contains('\\'))
            {
                if (ComputeShannonEntropy(trimmed) >= 3.6)
                    return true;
            }
        }

        return false;
    }

    private static double ComputeShannonEntropy(string input)
    {
        var freq = new Dictionary<char, int>();
        foreach (char c in input)
            freq[c] = freq.GetValueOrDefault(c) + 1;

        double entropy = 0;
        double len = input.Length;
        foreach (int count in freq.Values)
        {
            double p = count / len;
            entropy -= p * Math.Log2(p);
        }
        return entropy;
    }

    private static bool PassesLuhn(string digits)
    {
        int sum = 0;
        bool doubleDigit = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            int d = digits[i] - '0';
            if (doubleDigit)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
            doubleDigit = !doubleDigit;
        }
        return sum % 10 == 0;
    }

    [GeneratedRegex(@"^eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}$")]
    private static partial Regex JwtRegex();

    [GeneratedRegex(@"\b(AKIA[0-9A-Z]{16}|sk-[A-Za-z0-9_-]{20,}|ghp_[A-Za-z0-9]{30,}|AIza[0-9A-Za-z_-]{35}|xox[baprs]-[A-Za-z0-9-]{10,}|pk_live_[A-Za-z0-9]{16,}|sk_live_[A-Za-z0-9]{16,})\b")]
    private static partial Regex ApiKeyPrefixRegex();

    [GeneratedRegex(@"^(?:\d[ -]?){13,19}$")]
    private static partial Regex CardCandidateRegex();
}
