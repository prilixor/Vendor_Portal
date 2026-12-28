using System.Security.Claims;
using Prilixor.VendorPortal.Application.Onboarding;

namespace Prilixor.VendorPortal.API.Security;

internal static class SensitiveUploadAccess
{
    private static readonly HashSet<string> SensitiveFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "documents",
        "support",
        "prescriptions",
        "product-documents",
        "order-images",
    };

    public static bool IsSensitivePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return false;
        var path = rawPath.Replace('\\', '/');
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            path = path[4..];
        if (!path.StartsWith('/')) path = "/" + path;

        // /uploads/vendors/{vendorId}/{folder}/...
        // /vendors/{vendorId}/{folder}/...  (legacy /api/vendors static mapping)
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var vendorIndex = Array.FindIndex(parts, p => p.Equals("vendors", StringComparison.OrdinalIgnoreCase));
        if (vendorIndex < 0 || vendorIndex + 2 >= parts.Length) return false;
        return SensitiveFolders.Contains(parts[vendorIndex + 2]);
    }

    public static bool TryGetVendorSegment(string? rawPath, out string vendorSegment)
    {
        vendorSegment = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath)) return false;
        var path = rawPath.Replace('\\', '/');
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            path = path[4..];
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var vendorIndex = Array.FindIndex(parts, p => p.Equals("vendors", StringComparison.OrdinalIgnoreCase));
        if (vendorIndex < 0 || vendorIndex + 1 >= parts.Length) return false;
        vendorSegment = parts[vendorIndex + 1];
        return true;
    }

    public static bool CanRead(HttpContext http, string? rawPath)
    {
        if (!IsSensitivePath(rawPath)) return true;
        if (http.User.Identity?.IsAuthenticated != true) return false;

        var role = http.User.FindFirstValue(ClaimTypes.Role);
        if (http.User.IsInRole("admin") || string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            return true;

        if ((http.User.IsInRole("vendor") || string.Equals(role, "vendor", StringComparison.OrdinalIgnoreCase))
            && TryGetVendorSegment(rawPath, out var vendorSegment)
            && Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var vendorId)
            && string.Equals(vendorSegment, vendorId.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (http.User.IsInRole("customer") || string.Equals(role, "customer", StringComparison.OrdinalIgnoreCase))
        {
            var path = (rawPath ?? string.Empty).Replace('\\', '/');
            return path.Contains("/prescriptions/", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/order-images/", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    public static bool CanUpload(HttpContext http, string vendorId, string folderType)
    {
        if (http.User.Identity?.IsAuthenticated != true) return false;
        var role = http.User.FindFirstValue(ClaimTypes.Role);

        if (http.User.IsInRole("admin") || string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            return true;

        if (http.User.IsInRole("vendor") || string.Equals(role, "vendor", StringComparison.OrdinalIgnoreCase))
        {
            return Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var tokenVendorId)
                && string.Equals(vendorId, tokenVendorId.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        if (http.User.IsInRole("customer") || string.Equals(role, "customer", StringComparison.OrdinalIgnoreCase))
        {
            return folderType.Equals("Prescriptions", StringComparison.OrdinalIgnoreCase)
                || folderType.Equals("OrderImages", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
