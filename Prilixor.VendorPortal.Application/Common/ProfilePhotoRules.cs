using Prilixor.VendorPortal.Application.Abstractions;

namespace Prilixor.VendorPortal.Application.Common;

public static class ProfilePhotoRules
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static bool IsAllowedImage(string? contentType, string? fileName)
    {
        var ct = (contentType ?? string.Empty).Trim().ToLowerInvariant();
        if (ct is "image/jpeg" or "image/jpg" or "image/png" or "image/webp")
            return true;

        var ext = Path.GetExtension(fileName ?? string.Empty).Trim().ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp";
    }

    public static string? ResolveUrl(string? storedReference, IVendorFileUrlResolver resolver)
    {
        if (string.IsNullOrWhiteSpace(storedReference))
            return null;
        return resolver.Resolve(storedReference.Trim());
    }
}
