namespace Prilixor.VendorPortal.API.Security;

/// <summary>
/// Blocks anonymous or cross-vendor reads of KYC, support, prescription, and order files.
/// Catalog product images stay public.
/// </summary>
public sealed class SensitiveUploadGuardMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (SensitiveUploadAccess.IsSensitivePath(path) && !SensitiveUploadAccess.CanRead(context, path))
        {
            var authenticated = context.User.Identity?.IsAuthenticated == true;
            context.Response.StatusCode = authenticated ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                title = authenticated ? "auth.forbidden" : "auth.unauthorized",
                detail = authenticated
                    ? "You do not have access to this file."
                    : "Sign-in is required to open this file.",
                status = context.Response.StatusCode
            });
            return;
        }

        await next(context);
    }
}
