using System.Text.Json;
using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;
using Prilixor.VendorPortal.API.Extensions;
using Prilixor.VendorPortal.Application.Customers;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.API.EndPoints.Payments;

public sealed class AblePayWebhookEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("webhooks/ablepay");
        AllowAnonymous();
        DontAutoTag();
        Options(x => x.WithTags("Payments"));
    }

    public override async Task<Results<Ok, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var fields = await AblePayCallbackFields.ReadAsync(HttpContext.Request, ct);
        var result = await mediator.Send(new ProcessAblePayCallbackCommand(fields), ct);
        return result.IsSuccess ? TypedResults.Ok() : result.ToErrorResponse();
    }
}

public sealed class AblePayReturnEndpoint(IMediator mediator, IConfiguration configuration)
    : EndpointWithoutRequest<RedirectHttpResult>
{
    public override void Configure()
    {
        Post("payments/ablepay/return");
        AllowAnonymous();
        DontAutoTag();
        Options(x => x.WithTags("Payments"));
    }

    public override async Task<RedirectHttpResult> ExecuteAsync(CancellationToken ct)
    {
        var fields = await AblePayCallbackFields.ReadAsync(HttpContext.Request, ct);
        var result = await mediator.Send(new ProcessAblePayCallbackCommand(fields), ct);
        var paid = result.IsSuccess && result.Value.Paid;
        var source = result.IsSuccess ? result.Value.Source : null;
        var customerPortal = (configuration["CustomerPortalUrl"] ?? "https://blinksmed.com").Trim().TrimEnd('/');
        var mobileWeb = (configuration["MobileWebUrl"] ?? string.Empty).Trim().TrimEnd('/');
        var backToMobile = string.Equals(source, CheckoutSessionSources.CustomerMobile, StringComparison.OrdinalIgnoreCase)
            && mobileWeb.Length > 0;
        var target = backToMobile
            ? $"{mobileWeb}/?payment={(paid ? "success" : "failed")}"
            : $"{customerPortal}/customer/orders?payment={(paid ? "success" : "failed")}";
        return TypedResults.Redirect(target);
    }
}

internal static class AblePayCallbackFields
{
    public static async Task<Dictionary<string, string>> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return form.ToDictionary(field => field.Key, field => field.Value.ToString(), StringComparer.Ordinal);
        }

        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(body))
            return fields;

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return fields;

        foreach (var property in doc.RootElement.EnumerateObject())
        {
            fields[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                JsonValueKind.Null => string.Empty,
                _ => property.Value.GetRawText(),
            };
        }

        return fields;
    }
}
