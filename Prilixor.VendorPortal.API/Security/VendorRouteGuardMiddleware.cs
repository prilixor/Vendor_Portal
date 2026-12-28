using System.Security.Claims;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Onboarding;

namespace Prilixor.VendorPortal.API.Security;

/// <summary>
/// Locks vendor-scoped APIs to the signed-in vendor. Location lookups stay public
/// because customer address forms also use them.
/// </summary>
public sealed class VendorRouteGuardMiddleware(RequestDelegate next)
{
    private static readonly PathString VendorsPrefix = new("/api/vendors");

    public async Task InvokeAsync(HttpContext context, IVendorOnboardingRepository vendors)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments(VendorsPrefix, StringComparison.OrdinalIgnoreCase, out var rest))
        {
            await next(context);
            return;
        }

        var relative = rest.Value ?? string.Empty;
        if (IsPublicVendorPath(relative))
        {
            await next(context);
            return;
        }

        if (IsAdminVerifyPath(relative))
        {
            if (!IsInRole(context, "admin"))
            {
                await WriteProblem(context, StatusCodes.Status401Unauthorized, "auth.unauthorized", "Admin sign-in is required.");
                return;
            }

            await next(context);
            return;
        }

        if (IsInRole(context, "admin") && IsAdminVendorReadPath(context, relative))
        {
            if (!HasVendorsView(context))
            {
                await WriteProblem(context, StatusCodes.Status403Forbidden, "auth.forbidden", "Vendor view permission is required.");
                return;
            }

            await next(context);
            return;
        }

        if (!TryGetVendorId(context, out var tokenVendorId))
        {
            await WriteProblem(context, StatusCodes.Status401Unauthorized, "auth.unauthorized", "Vendor sign-in is required.");
            return;
        }

        if (TryGetRouteVendorId(relative, out var routeVendorId) && routeVendorId != tokenVendorId)
        {
            await WriteProblem(context, StatusCodes.Status403Forbidden, "auth.forbidden", "You can only access your own vendor account.");
            return;
        }

        if (IsOperationsPath(relative))
        {
            var vendor = await vendors.GetVendorByIdAsync(tokenVendorId, context.RequestAborted);
            if (vendor is null || vendor.IsDeleted || !string.Equals(vendor.AccountStatus, "active", StringComparison.OrdinalIgnoreCase))
            {
                await WriteProblem(context, StatusCodes.Status403Forbidden, "vendors.operations_locked", "Catalog, inventory, and orders unlock after vendor approval.");
                return;
            }

            if (!await HasUnlockedOperationsAsync(vendors, tokenVendorId, context.RequestAborted))
            {
                await WriteProblem(context, StatusCodes.Status403Forbidden, "vendors.operations_locked", "Catalog, inventory, and orders stay locked until the five KYC documents are uploaded and none are rejected.");
                return;
            }
        }

        await next(context);
    }

    private static bool IsPublicVendorPath(string relative) =>
        relative.Equals("/register", StringComparison.OrdinalIgnoreCase)
        || relative.StartsWith("/locations", StringComparison.OrdinalIgnoreCase);

    private static bool IsAdminVerifyPath(string relative) =>
        relative.Contains("/documents/", StringComparison.OrdinalIgnoreCase) && relative.EndsWith("/verify", StringComparison.OrdinalIgnoreCase)
        || relative.Contains("/bank-accounts/", StringComparison.OrdinalIgnoreCase) && relative.EndsWith("/verify", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] RequiredDocumentTypes =
    [
        "GST Certificate",
        "PAN Card",
        "Trade License",
        "Address Proof",
        "Cancelled Cheque",
    ];

    private static bool IsAdminVendorReadPath(HttpContext context, string relative)
    {
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            return false;

        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !Guid.TryParse(parts[0], out _)) return false;

        var resource = parts[1];
        return resource.Equals("profile", StringComparison.OrdinalIgnoreCase)
            || resource.Equals("documents", StringComparison.OrdinalIgnoreCase)
            || resource.Equals("bank-accounts", StringComparison.OrdinalIgnoreCase)
            || resource.Equals("service-areas", StringComparison.OrdinalIgnoreCase)
            || resource.Equals("listings", StringComparison.OrdinalIgnoreCase)
            || resource.Equals("working-hours", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasVendorsView(HttpContext context) =>
        string.Equals(context.User.FindFirstValue(AdminPermissions.AdminRoleClaimType), "super_admin", StringComparison.OrdinalIgnoreCase)
        || context.User.IsInRole("super_admin")
        || context.User.HasClaim(AdminPermissions.ClaimType, AdminPermissions.VendorsView);

    private static async Task<bool> HasUnlockedOperationsAsync(
        IVendorOnboardingRepository vendors,
        Guid vendorId,
        CancellationToken cancellationToken)
    {
        var documents = await vendors.GetVendorDocumentsAsync(vendorId, cancellationToken);
        var uploaded = documents
            .Where(d => !d.IsDeleted)
            .Select(d => d.DocumentType)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (RequiredDocumentTypes.Any(type => !uploaded.Contains(type)))
            return false;
        if (documents.Any(d => !d.IsDeleted && string.Equals(d.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase)))
            return false;

        var banks = await vendors.GetVendorBankAccountsAsync(vendorId, cancellationToken);
        if (banks.Any(b => !b.IsDeleted && string.Equals(b.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase)))
            return false;

        return true;
    }

    private static bool IsOperationsPath(string relative) =>
        relative.Contains("/listings", StringComparison.OrdinalIgnoreCase)
        || relative.Contains("/inventory", StringComparison.OrdinalIgnoreCase)
        || relative.Contains("/orders", StringComparison.OrdinalIgnoreCase)
        || relative.Contains("/dispatch", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetRouteVendorId(string relative, out Guid vendorId)
    {
        vendorId = Guid.Empty;
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && Guid.TryParse(parts[0], out vendorId);
    }

    private static bool TryGetVendorId(HttpContext context, out Guid vendorId)
    {
        vendorId = Guid.Empty;
        if (!IsInRole(context, "vendor")) return false;
        var sub = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out vendorId);
    }

    private static bool IsInRole(HttpContext context, string role) =>
        context.User.Identity?.IsAuthenticated == true
        && (context.User.IsInRole(role)
            || string.Equals(context.User.FindFirstValue(ClaimTypes.Role), role, StringComparison.OrdinalIgnoreCase));

    private static async Task WriteProblem(HttpContext context, int status, string title, string detail)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(new
        {
            title,
            detail,
            status
        });
    }
}
