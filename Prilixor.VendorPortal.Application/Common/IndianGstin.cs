using System.Text.RegularExpressions;

namespace Prilixor.VendorPortal.Application.Common;

/// <summary>
/// Indian GSTIN: 15 characters. Empty is allowed when GST is optional.
/// </summary>
public static partial class IndianGstin
{
    public const string Pattern = @"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z]{1}[1-9A-Z]{1}Z[0-9A-Z]{1}$";
    public const string InvalidMessage = "Enter a valid 15-character GSTIN.";

    public static bool IsBlank(string? value) => string.IsNullOrWhiteSpace(value);

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
        return GstinRegex().IsMatch(normalized);
    }

    public static bool IsValidOrBlank(string? value) =>
        IsBlank(value) || TryNormalize(value, out _);

    [GeneratedRegex(Pattern)]
    private static partial Regex GstinRegex();
}
