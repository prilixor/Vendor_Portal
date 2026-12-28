using System.Text.RegularExpressions;

namespace Prilixor.VendorPortal.Application.Common;

/// <summary>
/// Indian PIN: 6 digits, first digit 1–9.
/// </summary>
public static partial class IndianPostalCode
{
    public const string Pattern = @"^[1-9][0-9]{5}$";
    public const string InvalidMessage = "Enter a valid 6-digit PIN code.";

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = (value ?? string.Empty).Trim();
        return PostalRegex().IsMatch(normalized);
    }

    public static bool IsValid(string? value) => TryNormalize(value, out _);

    [GeneratedRegex(Pattern)]
    private static partial Regex PostalRegex();
}
