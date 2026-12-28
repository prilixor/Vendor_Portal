using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Prilixor.VendorPortal.API.EndPoints.Vendors;
using Prilixor.VendorPortal.API.Extensions;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Admin.WebsiteContent;

namespace Prilixor.VendorPortal.API.EndPoints.Admin;

public sealed class GetAdminWebsiteContentEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<FullWebsiteContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("website-content");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<FullWebsiteContentDto>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var result = await mediator.Send(new GetFullWebsiteContentQuery(), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateHomeContentEndpoint(IMediator mediator)
    : Endpoint<UpdateHomeContentCommand, Results<Ok<HomeContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/home");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<HomeContentDto>, ProblemHttpResult>> ExecuteAsync(UpdateHomeContentCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UploadHomeHeroImageEndpoint(IVendorUploadStorageService storage)
    : EndpointWithoutRequest<Results<Ok<HomeHeroImageUploadDto>, ProblemHttpResult>>
{
    private const long MaxBytes = 5 * 1024 * 1024;

    public override void Configure()
    {
        Post("website-content/home/hero-image");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
        AllowFileUploads();
    }

    public override async Task<Results<Ok<HomeHeroImageUploadDto>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var file = Files.FirstOrDefault();
        if (file is null || file.Length <= 0)
            return TypedResults.Problem(
                title: "website-content.hero_image.missing_file",
                detail: "Hero image file is required.",
                statusCode: 400);

        if (file.Length > MaxBytes)
            return TypedResults.Problem(
                title: "website-content.hero_image.too_large",
                detail: "Hero image must be 5MB or smaller.",
                statusCode: 400);

        var contentType = (file.ContentType ?? string.Empty).Trim().ToLowerInvariant();
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowed = contentType is "image/png" or "image/jpeg" or "image/jpg" or "image/webp" or "image/svg+xml" or "image/gif"
            || extension is ".png" or ".jpg" or ".jpeg" or ".webp" or ".svg" or ".gif";
        if (!allowed)
            return TypedResults.Problem(
                title: "website-content.hero_image.invalid_type",
                detail: "Hero image must be PNG, JPG, SVG, WebP, or GIF.",
                statusCode: 400);

        await using var stream = file.OpenReadStream();
        var publicBase = new Uri($"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}");
        var persist = await storage.PersistVendorUploadAsync(
            "common",
            file.FileName,
            file.ContentType,
            stream,
            publicBase,
            ct,
            VendorFileFolderType.WebsiteHero);

        return TypedResults.Ok(new HomeHeroImageUploadDto { FileUrl = persist.BrowserAccessibleUrl });
    }
}

public sealed class UpdateAboutContentEndpoint(IMediator mediator)
    : Endpoint<UpdateAboutContentCommand, Results<Ok<AboutContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/about");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<AboutContentDto>, ProblemHttpResult>> ExecuteAsync(UpdateAboutContentCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertAudienceCategoryEndpoint(IMediator mediator)
    : Endpoint<UpsertAudienceCategoryCommand, Results<Ok<AudienceCategoryDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/about/audiences");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<AudienceCategoryDto>, ProblemHttpResult>> ExecuteAsync(UpsertAudienceCategoryCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteAudienceCategoryEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/about/audiences/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid category ID.");

        var result = await mediator.Send(new DeleteAudienceCategoryCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateServicesHeaderEndpoint(IMediator mediator)
    : Endpoint<UpdateServicesHeaderCommand, Results<Ok<ServicesHeaderDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/services");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<ServicesHeaderDto>, ProblemHttpResult>> ExecuteAsync(UpdateServicesHeaderCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertServiceItemEndpoint(IMediator mediator)
    : Endpoint<UpsertServiceItemCommand, Results<Ok<ServiceItemDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/services/items");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<ServiceItemDto>, ProblemHttpResult>> ExecuteAsync(UpsertServiceItemCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteServiceItemEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/services/items/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid service ID.");

        var result = await mediator.Send(new DeleteServiceItemCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertFaqCategoryEndpoint(IMediator mediator)
    : Endpoint<UpsertFaqCategoryCommand, Results<Ok<FaqCategoryDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/faqs/categories");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<FaqCategoryDto>, ProblemHttpResult>> ExecuteAsync(UpsertFaqCategoryCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertFaqItemEndpoint(IMediator mediator)
    : Endpoint<UpsertFaqItemCommand, Results<Ok<FaqItemDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/faqs/items");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<FaqItemDto>, ProblemHttpResult>> ExecuteAsync(UpsertFaqItemCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteFaqItemEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/faqs/items/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid FAQ ID.");

        var result = await mediator.Send(new DeleteFaqItemCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateContactContentEndpoint(IMediator mediator)
    : Endpoint<UpdateContactContentCommand, Results<Ok<ContactContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/contact");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<ContactContentDto>, ProblemHttpResult>> ExecuteAsync(UpdateContactContentCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateRentVsBuyHeaderEndpoint(IMediator mediator)
    : Endpoint<UpdateRentVsBuyHeaderCommand, Results<Ok<RentVsBuyContentDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/rent-vs-buy");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<RentVsBuyContentDto>, ProblemHttpResult>> ExecuteAsync(UpdateRentVsBuyHeaderCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertRentVsBuyFeatureEndpoint(IMediator mediator)
    : Endpoint<UpsertRentVsBuyFeatureCommand, Results<Ok<RentVsBuyFeatureRowDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/rent-vs-buy/features");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<RentVsBuyFeatureRowDto>, ProblemHttpResult>> ExecuteAsync(UpsertRentVsBuyFeatureCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteRentVsBuyFeatureEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/rent-vs-buy/features/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid Feature Row ID.");

        var result = await mediator.Send(new DeleteRentVsBuyFeatureCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertRentVsBuyCardEndpoint(IMediator mediator)
    : Endpoint<UpsertRentVsBuyCardCommand, Results<Ok<RentVsBuyCardDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/rent-vs-buy/cards");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<RentVsBuyCardDto>, ProblemHttpResult>> ExecuteAsync(UpsertRentVsBuyCardCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteRentVsBuyCardEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/rent-vs-buy/cards/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid Card ID.");

        var result = await mediator.Send(new DeleteRentVsBuyCardCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateGlobalSettingsEndpoint(IMediator mediator)
    : Endpoint<UpdateGlobalSettingsCommand, Results<Ok<WebsiteSettingsDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/settings");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<WebsiteSettingsDto>, ProblemHttpResult>> ExecuteAsync(UpdateGlobalSettingsCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpdateHowItWorksHeaderEndpoint(IMediator mediator)
    : Endpoint<UpdateHowItWorksHeaderCommand, Results<Ok<HowItWorksHeaderDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/how-it-works/header");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<HowItWorksHeaderDto>, ProblemHttpResult>> ExecuteAsync(UpdateHowItWorksHeaderCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertHowItWorksStepEndpoint(IMediator mediator)
    : Endpoint<UpsertHowItWorksStepCommand, Results<Ok<HowItWorksStepDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/how-it-works/steps");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<HowItWorksStepDto>, ProblemHttpResult>> ExecuteAsync(UpsertHowItWorksStepCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteHowItWorksStepEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/how-it-works/steps/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid Step ID.");

        var result = await mediator.Send(new DeleteHowItWorksStepCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class SetRentalCitiesEnabledEndpoint(IMediator mediator)
    : Endpoint<SetRentalCitiesEnabledCommand, Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Put("website-content/rental-cities/enabled");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(SetRentalCitiesEnabledCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class UpsertRentalCityEndpoint(IMediator mediator)
    : Endpoint<UpsertRentalCityCommand, Results<Ok<RentalCityDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/rental-cities");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<RentalCityDto>, ProblemHttpResult>> ExecuteAsync(UpsertRentalCityCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class DeleteRentalCityEndpoint(IMediator mediator)
    : EndpointWithoutRequest<Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Delete("website-content/rental-cities/{id}");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(CancellationToken ct)
    {
        var idStr = Route<string>("id");
        if (!Guid.TryParse(idStr, out var id))
            return TypedResults.Problem("Invalid city ID.");

        var result = await mediator.Send(new DeleteRentalCityCommand(id), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class MoveRentalCityEndpoint(IMediator mediator)
    : Endpoint<MoveRentalCityCommand, Results<Ok<bool>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("website-content/rental-cities/move");
        Group<AdminApiGroup>();
        Policies("Perm:catalog.manage");
    }

    public override async Task<Results<Ok<bool>, ProblemHttpResult>> ExecuteAsync(MoveRentalCityCommand req, CancellationToken ct)
    {
        var result = await mediator.Send(req, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}


