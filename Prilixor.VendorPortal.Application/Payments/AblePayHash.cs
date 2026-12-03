using System.Security.Cryptography;
using System.Text;

namespace Prilixor.VendorPortal.Application.Payments;

/// <summary>
/// AblePay hash from integration guide appendix 2: salt, then each non-empty field value
/// in ascending field-name order, joined with '|', then uppercase SHA-512.
/// The hash field itself is not included.
/// </summary>
public static class AblePayHash
{
    public static string Compute(string salt, IEnumerable<KeyValuePair<string, string>> fields)
    {
        if (string.IsNullOrEmpty(salt))
            throw new ArgumentException("AblePay salt is required.", nameof(salt));

        var values = fields
            .Where(pair => !string.IsNullOrEmpty(pair.Key)
                && !pair.Key.Equals("hash", StringComparison.OrdinalIgnoreCase))
            .Select(pair => new KeyValuePair<string, string>(pair.Key, (pair.Value ?? string.Empty).Trim()))
            .Where(pair => pair.Value.Length > 0)
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Value);

        var hashData = salt + string.Concat(values.Select(value => "|" + value));
        return Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(hashData)));
    }

    public static bool Verify(string salt, IReadOnlyDictionary<string, string> fields)
    {
        if (string.IsNullOrEmpty(salt) || !TryGet(fields, "hash", out var actual))
            return false;

        var expected = Compute(salt, fields);
        var provided = actual.Trim().ToUpperInvariant();
        if (expected.Length != provided.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(provided));
    }

    public static bool TryGet(IReadOnlyDictionary<string, string> fields, string name, out string value)
    {
        foreach (var pair in fields)
        {
            if (pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(pair.Value))
            {
                value = pair.Value.Trim();
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}

public static class AblePayOrderIds
{
    public const int MaxLength = 30;

    /// <summary>BM plus 28 hex characters. AblePay rejects an order id longer than 30 characters.</summary>
    public static string Create() => "BM" + Guid.NewGuid().ToString("N")[..28];
}
