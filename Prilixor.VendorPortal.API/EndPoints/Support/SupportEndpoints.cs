using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Prilixor.VendorPortal.Application.Support;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.API.Extensions;
using Prilixor.VendorPortal.API.Security;

namespace Prilixor.VendorPortal.API.EndPoints.Support;

public static class SupportEndpoints
{
    public static void MapSupportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("api/support").WithTags("Support");

        group.MapPost("tickets", CreateTicket)
            .WithName("CreateSupportTicket");

        group.MapGet("tickets/vendor/{vendorId}", GetVendorTickets)
            .WithName("GetVendorSupportTickets");

        group.MapGet("tickets/{ticketId}/messages", GetTicketMessages)
            .WithName("GetSupportTicketMessages");

        group.MapPost("tickets/{ticketId}/messages", SendMessage)
            .WithName("SendSupportMessage");

        group.MapPost("ai-chat", AiChat)
            .WithName("AiSupportChat");

        group.MapPost("upload", UploadSupportFile)
            .WithName("UploadSupportAttachment");

        group.MapGet("admin/tickets", GetAllTickets)
            .WithName("GetAllSupportTickets");

        group.MapGet("admin/tickets/summaries", GetTicketSummaries)
            .WithName("GetAdminSupportTicketSummaries");

        group.MapGet("admin/tickets/{ticketId}", GetAdminTicket)
            .WithName("GetAdminSupportTicket");

        group.MapGet("admin/unread-count", GetAdminUnreadCount)
            .WithName("GetAdminSupportUnreadCount");

        group.MapPatch("admin/tickets/{ticketId}/status", UpdateTicketStatus)
            .WithName("UpdateSupportTicketStatus");
    }

    private static async Task<IResult> CreateTicket(
        HttpContext http,
        [FromBody] CreateSupportTicketRequest request,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireVendor(http, out var vendorId);
        if (denied is not null) return denied;

        var command = new CreateSupportTicketCommand(vendorId.ToString(), request.Category, request.Subject, request.Message);
        var result = await mediator.Send(command, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> GetVendorTickets(
        HttpContext http,
        string vendorId,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        if (!SupportAccess.IsAuthenticated(http))
            return SupportAccess.Unauthorized();

        if (SupportAccess.IsInRole(http, "vendor"))
        {
            var denied = SupportAccess.RequireVendor(http, out var tokenVendorId);
            if (denied is not null) return denied;
            if (!Guid.TryParse(vendorId, out var requested) || requested != tokenVendorId)
                return SupportAccess.Forbidden("You can only access your own vendor account.");
        }
        else if (!SupportAccess.HasAdminPermission(http, Prilixor.VendorPortal.Application.Onboarding.AdminPermissions.SupportManage))
        {
            return SupportAccess.Forbidden("You can only access your own support tickets.");
        }

        var query = new GetVendorSupportTicketsQuery(vendorId);
        var result = await mediator.Send(query, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> GetTicketMessages(
        HttpContext http,
        string ticketId,
        [FromServices] IMediator mediator,
        [FromServices] IVendorOnboardingRepository vendors,
        CancellationToken cancellationToken,
        [FromQuery] bool markReadForAdmin = false)
    {
        var access = await SupportAccess.RequireTicketAccessAsync(http, vendors, ticketId, cancellationToken);
        if (access.Error is not null) return access.Error;

        var isSupportAdmin = SupportAccess.HasAdminPermission(http, Prilixor.VendorPortal.Application.Onboarding.AdminPermissions.SupportManage);
        var query = new GetSupportTicketMessagesQuery(ticketId, markReadForAdmin && isSupportAdmin);
        var result = await mediator.Send(query, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> SendMessage(
        HttpContext http,
        string ticketId,
        [FromBody] SendSupportMessageRequest request,
        [FromServices] IMediator mediator,
        [FromServices] IVendorOnboardingRepository vendors,
        CancellationToken cancellationToken)
    {
        var access = await SupportAccess.RequireTicketAccessAsync(http, vendors, ticketId, cancellationToken);
        if (access.Error is not null) return access.Error;

        string senderId;
        string senderType;
        if (SupportAccess.IsInRole(http, "vendor") && SupportAccess.TryGetUserId(http, out var vendorId)
            && access.Ticket!.VendorId == vendorId)
        {
            senderId = vendorId.ToString();
            senderType = "Vendor";
        }
        else if (SupportAccess.HasAdminPermission(http, Prilixor.VendorPortal.Application.Onboarding.AdminPermissions.SupportManage)
            && SupportAccess.TryGetUserId(http, out var adminId))
        {
            senderId = adminId.ToString();
            senderType = "Admin";
        }
        else
        {
            return SupportAccess.Forbidden("You cannot send messages on this ticket.");
        }

        string? attachmentUrls = null;
        if (request.AttachmentUrls is { Count: > 0 })
        {
            attachmentUrls = System.Text.Json.JsonSerializer.Serialize(request.AttachmentUrls);
        }

        var command = new SendSupportMessageCommand(
            ticketId,
            senderId,
            senderType,
            request.Message,
            attachmentUrls);
        var result = await mediator.Send(command, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> AiChat(
        HttpContext http,
        [FromBody] AiChatRequest request,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireVendor(http, out var vendorId);
        if (denied is not null) return denied;

        var command = new AiChatCommand(vendorId.ToString(), request.Message, request.Category, request.Subject, request.ForceNewTicket, request.AttachmentUrls);
        var result = await mediator.Send(command, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> UploadSupportFile(
        HttpContext http,
        HttpRequest request,
        IVendorUploadStorageService storage,
        CancellationToken cancellationToken)
    {
        string vendorId;
        if (SupportAccess.IsInRole(http, "vendor"))
        {
            var denied = SupportAccess.RequireVendor(http, out var tokenVendorId);
            if (denied is not null) return denied;
            vendorId = tokenVendorId.ToString();
        }
        else
        {
            var denied = SupportAccess.RequireSupportAdmin(http, out _);
            if (denied is not null) return denied;
            vendorId = "common";
        }

        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { detail = "Request must be multipart/form-data." });
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files["file"] ?? form.Files.FirstOrDefault();
        if (SupportAccess.IsInRole(http, "admin"))
        {
            var requestedVendorId = (form["vendorId"].ToString() ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(requestedVendorId))
                vendorId = requestedVendorId;
        }

        if (file is null || file.Length == 0)
        {
            return Results.BadRequest(new { detail = "No file provided." });
        }

        await using var readStream = file.OpenReadStream();
        var publicBase = new Uri($"{request.Scheme}://{request.Host}");
        var persist = await storage.PersistVendorUploadAsync(
            vendorId,
            file.FileName,
            file.ContentType,
            readStream,
            publicBase,
            cancellationToken,
            VendorFileFolderType.Support);

        return Results.Ok(new
        {
            fileUrl = persist.BrowserAccessibleUrl,
            fileName = Path.GetFileName(persist.StoredReference),
            originalFileName = file.FileName,
            contentType = file.ContentType,
            size = file.Length
        });
    }

    private static async Task<IResult> GetAllTickets(
        HttpContext http,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireSupportAdmin(http, out _);
        if (denied is not null) return denied;

        var query = new GetAllSupportTicketsQuery();
        var result = await mediator.Send(query, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> GetTicketSummaries(
        HttpContext http,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 8,
        [FromQuery] bool unreadOnly = false)
    {
        var denied = SupportAccess.RequireSupportAdmin(http, out _);
        if (denied is not null) return denied;

        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 100 ? 8 : pageSize;
        var result = await mediator.Send(
            new GetAdminSupportTicketListQuery(search, status, page, pageSize, unreadOnly),
            cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> GetAdminTicket(
        HttpContext http,
        string ticketId,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireSupportAdmin(http, out _);
        if (denied is not null) return denied;

        if (!Guid.TryParse(ticketId, out var id))
            return Results.BadRequest(new { detail = "Invalid ticket id." });

        var result = await mediator.Send(new GetAdminSupportTicketQuery(id), cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }

    private static async Task<IResult> GetAdminUnreadCount(
        HttpContext http,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireSupportAdmin(http, out _);
        if (denied is not null) return denied;

        var result = await mediator.Send(new GetAdminSupportUnreadCountQuery(), cancellationToken);
        return result.IsSuccess ? Results.Ok(new { count = result.Value }) : result.ToErrorResponse();
    }

    private static async Task<IResult> UpdateTicketStatus(
        HttpContext http,
        string ticketId,
        [FromBody] UpdateTicketStatusRequest request,
        [FromServices] IMediator mediator,
        CancellationToken cancellationToken)
    {
        var denied = SupportAccess.RequireSupportAdmin(http, out var adminId);
        if (denied is not null) return denied;

        var command = new UpdateSupportTicketStatusCommand(ticketId, request.Status, adminId.ToString());
        var result = await mediator.Send(command, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToErrorResponse();
    }
}

public record CreateSupportTicketRequest(string VendorId, string Category, string Subject, string Message);
public record SendSupportMessageRequest(
    string SenderId,
    string SenderType,
    string Message,
    List<string>? AttachmentUrls = null);
public record UpdateTicketStatusRequest(string Status, string AdminId);
public record AiChatRequest(string VendorId, string Message, string? Category, string? Subject, bool ForceNewTicket = false, List<string>? AttachmentUrls = null);
