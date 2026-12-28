using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Prilixor.VendorPortal.API.Extensions;
using Prilixor.VendorPortal.Application.Admin.WebsiteContent;

namespace Prilixor.VendorPortal.API.EndPoints.Common;

public sealed class PublicWebsiteContentEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<FullWebsiteContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("common/website-content");
        AllowAnonymous();
    }

    public override async Task<Results<Ok<FullWebsiteContentDto>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var result = await mediator.Send(new GetFullWebsiteContentQuery(), ct);
        if (result.IsSuccess && result.Value.RentalCities is not null)
        {
            result.Value.RentalCities = result.Value.Settings.ShowRentalCities
                ? result.Value.RentalCities.Where(city => city.IsPublished).ToList()
                : [];
        }

        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class PublicSitemapEndpoint(IMediator mediator) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("common/sitemap");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await mediator.Send(new GetPublicSitemapQuery(), ct);
        if (!result.IsSuccess)
        {
            await Send.ErrorsAsync(cancellation: ct);
            return;
        }

        HttpContext.Response.Headers.CacheControl = "public, max-age=300";
        await Send.StringAsync(result.Value, 200, "application/xml; charset=utf-8", ct);
    }
}
