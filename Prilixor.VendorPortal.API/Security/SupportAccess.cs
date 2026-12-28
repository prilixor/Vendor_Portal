using System.Security.Claims;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Onboarding;
using Prilixor.VendorPortal.Domain.Support;

namespace Prilixor.VendorPortal.API.Security;

internal static class SupportAccess
{
    public static bool IsAuthenticated(HttpContext http) =>
        http.User.Identity?.IsAuthenticated == true;

    public static bool IsInRole(HttpContext http, string role) =>
        IsAuthenticated(http)
        && (http.User.IsInRole(role)
            || string.Equals(http.User.FindFirstValue(ClaimTypes.Role), role, StringComparison.OrdinalIgnoreCase));

    public static bool IsSuperAdmin(HttpContext http) =>
        IsInRole(http, "admin")
        && (string.Equals(http.User.FindFirstValue(AdminPermissions.AdminRoleClaimType), "super_admin", StringComparison.OrdinalIgnoreCase)
            || http.User.IsInRole("super_admin"));

    public static bool HasAdminPermission(HttpContext http, string permission) =>
        IsInRole(http, "admin")
        && (IsSuperAdmin(http) || http.User.HasClaim(AdminPermissions.ClaimType, permission));

    public static bool TryGetUserId(HttpContext http, out Guid userId)
    {
        userId = Guid.Empty;
        var sub = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    public static IResult Unauthorized(string detail = "Sign-in is required.") =>
        Results.Json(new { title = "auth.unauthorized", detail, status = 401 }, statusCode: StatusCodes.Status401Unauthorized);

    public static IResult Forbidden(string detail = "You do not have access to this resource.") =>
        Results.Json(new { title = "auth.forbidden", detail, status = 403 }, statusCode: StatusCodes.Status403Forbidden);

    public static IResult? RequireAuthenticated(HttpContext http) =>
        IsAuthenticated(http) ? null : Unauthorized();

    public static IResult? RequireVendor(HttpContext http, out Guid vendorId)
    {
        vendorId = Guid.Empty;
        if (!IsAuthenticated(http)) return Unauthorized("Vendor sign-in is required.");
        if (!IsInRole(http, "vendor") || !TryGetUserId(http, out vendorId))
            return Forbidden("Vendor access is required.");
        return null;
    }

    public static IResult? RequireSupportAdmin(HttpContext http, out Guid adminId)
    {
        adminId = Guid.Empty;
        if (!IsAuthenticated(http)) return Unauthorized("Admin sign-in is required.");
        if (!HasAdminPermission(http, AdminPermissions.SupportManage) || !TryGetUserId(http, out adminId))
            return Forbidden("Support management permission is required.");
        return null;
    }

    public static async Task<(IResult? Error, SupportTicket? Ticket)> RequireTicketAccessAsync(
        HttpContext http,
        IVendorOnboardingRepository vendors,
        string ticketId,
        CancellationToken cancellationToken)
    {
        if (!IsAuthenticated(http))
            return (Unauthorized(), null);

        if (!Guid.TryParse(ticketId, out var id))
            return (Results.BadRequest(new { detail = "Invalid ticket id." }), null);

        var ticket = await vendors.GetSupportTicketByIdAsync(id, cancellationToken);
        if (ticket is null || ticket.IsDeleted)
            return (Results.NotFound(new { detail = "Support ticket not found." }), null);

        if (IsInRole(http, "vendor") && TryGetUserId(http, out var vendorId) && ticket.VendorId == vendorId)
            return (null, ticket);

        if (HasAdminPermission(http, AdminPermissions.SupportManage))
            return (null, ticket);

        return (Forbidden("You can only access your own support tickets."), null);
    }
}
