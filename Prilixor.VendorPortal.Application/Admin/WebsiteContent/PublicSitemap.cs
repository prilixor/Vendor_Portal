using System.Net;
using System.Text;

namespace Prilixor.VendorPortal.Application.Admin.WebsiteContent;

public static class PublicSitemap
{
    public const string Origin = "https://blinksmed.com";

    private static readonly (string Path, string ChangeFreq, string Priority)[] CorePages =
    [
        ("/", "weekly", "1.0"),
        ("/about", "monthly", "0.8"),
        ("/faq", "monthly", "0.8"),
        ("/contact", "monthly", "0.8"),
        ("/customer/shop", "daily", "0.9"),
    ];

    private static readonly (string Path, string ChangeFreq, string Priority)[] LegalPages =
    [
        ("/terms-and-conditions", "yearly", "0.3"),
        ("/privacy-policy", "yearly", "0.3"),
        ("/vendor-seller-policy", "yearly", "0.3"),
        ("/rental-and-purchase-policy", "yearly", "0.3"),
        ("/cancellation-refund-policy", "yearly", "0.3"),
        ("/shipping-delivery-policy", "yearly", "0.3"),
        ("/grievance-redressal-policy", "yearly", "0.3"),
    ];

    public static string Build(bool includeRentalPages, IEnumerable<string> citySlugs)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        builder.AppendLine("""<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">""");

        foreach (var page in CorePages)
            AppendUrl(builder, page.Path, page.ChangeFreq, page.Priority);

        if (includeRentalPages)
        {
            AppendUrl(builder, "/rent", "weekly", "0.8");
            foreach (var slug in citySlugs)
            {
                var normalized = RentalCityDefaults.NormalizeSlug(slug, slug);
                if (string.IsNullOrWhiteSpace(normalized))
                    continue;
                AppendUrl(builder, $"/rent/{normalized}", "weekly", "0.8");
            }
        }

        foreach (var page in LegalPages)
            AppendUrl(builder, page.Path, page.ChangeFreq, page.Priority);

        builder.AppendLine("</urlset>");
        return builder.ToString();
    }

    private static void AppendUrl(StringBuilder builder, string path, string changeFreq, string priority)
    {
        var loc = path == "/" ? $"{Origin}/" : $"{Origin}{path}";
        builder.AppendLine("  <url>");
        builder.AppendLine($"    <loc>{WebUtility.HtmlEncode(loc)}</loc>");
        builder.AppendLine($"    <changefreq>{changeFreq}</changefreq>");
        builder.AppendLine($"    <priority>{priority}</priority>");
        builder.AppendLine("  </url>");
    }
}
