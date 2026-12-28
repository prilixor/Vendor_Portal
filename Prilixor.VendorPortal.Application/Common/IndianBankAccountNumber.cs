using System.Text.RegularExpressions;

namespace Prilixor.VendorPortal.Application.Common;

/// <summary>
/// Indian bank account numbers are 9 to 18 digits.
/// </summary>
public static partial class IndianBankAccountNumber
{
    public const string Pattern = @"^\d{9,18}$";
    public const string InvalidMessage = "Enter a valid bank account number with 9 to 18 digits.";

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = (value ?? string.Empty).Trim();
        return AccountRegex().IsMatch(normalized);
    }

    public static bool IsValid(string? value) => TryNormalize(value, out _);

    [GeneratedRegex(Pattern)]
    private static partial Regex AccountRegex();
}
