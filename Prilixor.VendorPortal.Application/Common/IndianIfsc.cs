using System.Text.RegularExpressions;

namespace Prilixor.VendorPortal.Application.Common;

/// <summary>
/// Indian IFSC: 4 letters, a zero, then 6 alphanumeric characters.
/// </summary>
public static partial class IndianIfsc
{
    public const string Pattern = @"^[A-Z]{4}0[A-Z0-9]{6}$";
    public const string InvalidMessage = "Enter a valid 11-character IFSC code.";

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
        return IfscRegex().IsMatch(normalized);
    }

    public static bool IsValid(string? value) => TryNormalize(value, out _);

    [GeneratedRegex(Pattern)]
    private static partial Regex IfscRegex();
}
