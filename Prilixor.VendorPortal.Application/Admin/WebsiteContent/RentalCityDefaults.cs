using System.Globalization;
using System.Text;

namespace Prilixor.VendorPortal.Application.Admin.WebsiteContent;

public static class RentalCityDefaults
{
    public static readonly (string Slug, string Name, string Note)[] Cities =
    [
        ("ahmedabad", "Ahmedabad", "Home care and hospital discharge across Ahmedabad, including Ambli and Bopal."),
        ("gandhinagar", "Gandhinagar", "Equipment for home recovery and clinics in Gandhinagar."),
        ("vadodara", "Vadodara", "Rental equipment for patients and hospitals in Vadodara."),
        ("bhavnagar", "Bhavnagar", "Home-care equipment for families in Bhavnagar."),
        ("rajkot", "Rajkot", "Medical equipment rental for families and clinics in Rajkot."),
        ("surat", "Surat", "Medical equipment rental for homes and clinics in Surat."),
        ("jamnagar", "Jamnagar", "Rental equipment for recovery at home in Jamnagar."),
        ("junagadh", "Junagadh", "Hospital beds, wheelchairs, and oxygen machines for Junagadh."),
    ];

    public static string? NormalizeSlug(string? slug, string name)
    {
        var source = string.IsNullOrWhiteSpace(slug) ? name : slug;
        var lower = source.Trim().ToLower(CultureInfo.InvariantCulture);
        var compact = new StringBuilder(lower.Length);
        var dash = false;
        foreach (var ch in lower)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (dash && compact.Length > 0)
                    compact.Append('-');
                dash = false;
                compact.Append(ch);
                continue;
            }

            if (compact.Length > 0)
                dash = true;
        }

        var normalized = compact.ToString().Trim('-');
        if (normalized.Length == 0)
            return null;
        return normalized.Length <= 80 ? normalized : normalized[..80].Trim('-');
    }
}
