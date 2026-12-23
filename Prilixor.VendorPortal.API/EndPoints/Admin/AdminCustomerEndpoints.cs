using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Prilixor.VendorPortal.API.EndPoints.Vendors;
using Prilixor.VendorPortal.API.Extensions;
using Prilixor.VendorPortal.Application.Customers;
using Prilixor.VendorPortal.Application.Onboarding;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.API.EndPoints.Admin;

public sealed class GetAdminCustomersRequest
{
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public sealed class GetAdminCustomersEndpoint(IMediator mediator)
    : Endpoint<GetAdminCustomersRequest, Results<Ok<List<AdminCustomerListItemDto>>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("customers");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersView}");
    }

    public override async Task<Results<Ok<List<AdminCustomerListItemDto>>, ProblemHttpResult>> ExecuteAsync(
        GetAdminCustomersRequest req, CancellationToken ct)
    {
        var result = await mediator.Send(new GetAdminCustomersQuery(req.Search, req.Page, req.PageSize), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class GetAdminCustomerSummariesRequest
{
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 8;
}

public sealed class GetAdminCustomerSummariesEndpoint(IMediator mediator)
    : Endpoint<GetAdminCustomerSummariesRequest, Results<Ok<AdminCustomerListResult>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("customers/summaries");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersView}");
    }

    public override async Task<Results<Ok<AdminCustomerListResult>, ProblemHttpResult>> ExecuteAsync(
        GetAdminCustomerSummariesRequest req, CancellationToken ct)
    {
        var page = req.Page < 1 ? 1 : req.Page;
        var pageSize = req.PageSize is < 1 or > 100 ? 8 : req.PageSize;
        var result = await mediator.Send(new GetAdminCustomerListQuery(req.Search, page, pageSize), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class GetAdminCustomerDetailRequest
{
    public int OrdersPage { get; set; } = 1;
    public int OrdersPageSize { get; set; } = 10;
}

public sealed class GetAdminCustomerDetailEndpoint(IMediator mediator)
    : Endpoint<GetAdminCustomerDetailRequest, Results<Ok<AdminCustomerDetailDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("customers/{customerId}");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersView}");
    }

    public override async Task<Results<Ok<AdminCustomerDetailDto>, ProblemHttpResult>> ExecuteAsync(
        GetAdminCustomerDetailRequest req, CancellationToken ct)
    {
        var idStr = Route<string>("customerId");
        if (!Guid.TryParse(idStr, out var customerId))
            return TypedResults.Problem(title: "validation.error", detail: "Invalid customer id.", statusCode: 400);

        var page = req.OrdersPage < 1 ? 1 : req.OrdersPage;
        var pageSize = req.OrdersPageSize is < 1 or > 50 ? 10 : req.OrdersPageSize;
        var result = await mediator.Send(new GetAdminCustomerDetailQuery(customerId, page, pageSize), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class GetAdminOrderableListingsRequest
{
    public string? Search { get; set; }
    public int Take { get; set; } = 40;
    public bool? IsChemical { get; set; }
}

public sealed class GetAdminOrderableListingsEndpoint(IMediator mediator)
    : Endpoint<GetAdminOrderableListingsRequest, Results<Ok<List<AdminOrderableListingDto>>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("orderable-listings");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersPlaceOrder}");
    }

    public override async Task<Results<Ok<List<AdminOrderableListingDto>>, ProblemHttpResult>> ExecuteAsync(
        GetAdminOrderableListingsRequest req, CancellationToken ct)
    {
        var result = await mediator.Send(new GetAdminOrderableListingsQuery(req.Search, req.Take, req.IsChemical), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class GetAdminListingEligibleVendorsRequest
{
    public Guid ListingId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? CustomerAddressId { get; set; }
    public int Quantity { get; set; } = 1;
    public Guid? ProductVariantId { get; set; }
    public string DeliveryOption { get; set; } = "standard";
}

public sealed class GetAdminListingEligibleVendorsEndpoint(IMediator mediator)
    : Endpoint<GetAdminListingEligibleVendorsRequest, Results<Ok<List<AdminEligibleVendorDto>>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Get("listings/{listingId}/eligible-vendors");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersPlaceOrder}");
    }

    public override async Task<Results<Ok<List<AdminEligibleVendorDto>>, ProblemHttpResult>> ExecuteAsync(
        GetAdminListingEligibleVendorsRequest req, CancellationToken ct)
    {
        var result = await mediator.Send(new GetAdminListingEligibleVendorsQuery(
            req.ListingId,
            req.CustomerId,
            req.CustomerAddressId,
            req.Quantity,
            req.ProductVariantId,
            req.DeliveryOption), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}

public sealed class AdminPlaceCustomerOrdersRequest
{
    public string? CustomerAddressId { get; set; }
    public string DeliveryOption { get; set; } = "standard";
    public List<CartLineApiRequest> Lines { get; set; } = [];
    public string? DiscountCode { get; set; }
}

public sealed class CartLineApiRequest
{
    public Guid ListingId { get; set; }
    public int Quantity { get; set; } = 1;
    public int RentalDays { get; set; }
    public string RentalPeriodUnit { get; set; } = "day";
    public string OrderType { get; set; } = "rent";
    public Guid? ProductVariantId { get; set; }
    public Guid? DoctorId { get; set; }
    public Guid? HospitalId { get; set; }
    public string? ContactNumber { get; set; }
    public string? ReferenceNumber { get; set; }
    public Guid? RentalPricingPlanId { get; set; }
    public DateOnly? RentalStartDate { get; set; }
    public Guid? PreferredVendorId { get; set; }
}

public sealed class AdminPlaceCustomerOrdersEndpoint(IMediator mediator)
    : Endpoint<AdminPlaceCustomerOrdersRequest, Results<Ok<CustomerCheckoutDto>, ProblemHttpResult>>
{
    public override void Configure()
    {
        Post("customers/{customerId}/orders");
        Group<AdminApiGroup>();
        Policies($"Perm:{AdminPermissions.CustomersPlaceOrder}");
    }

    public override async Task<Results<Ok<CustomerCheckoutDto>, ProblemHttpResult>> ExecuteAsync(
        AdminPlaceCustomerOrdersRequest req, CancellationToken ct)
    {
        var adminIdStr = HttpContext.ResolveAdminUserId();
        if (!Guid.TryParse(adminIdStr, out var adminId))
            return TypedResults.Problem(title: "auth.forbidden", detail: "Admin identity required.", statusCode: 401);

        var idStr = Route<string>("customerId");
        if (!Guid.TryParse(idStr, out var customerId))
            return TypedResults.Problem(title: "validation.error", detail: "Invalid customer id.", statusCode: 400);

        Guid? addressId = null;
        if (!string.IsNullOrWhiteSpace(req.CustomerAddressId))
        {
            if (!Guid.TryParse(req.CustomerAddressId, out var aid))
                return TypedResults.Problem(title: "validation.error", detail: "Invalid address id.", statusCode: 400);
            addressId = aid;
        }

        var lines = req.Lines.Select(l => new CartLineRequest(
            l.ListingId, l.Quantity, l.RentalDays, l.RentalPeriodUnit, l.OrderType,
            l.ProductVariantId, l.DoctorId, l.HospitalId, l.ContactNumber, l.ReferenceNumber,
            l.RentalPricingPlanId, l.RentalStartDate, PreferredVendorId: l.PreferredVendorId)).ToList();

        var result = await mediator.Send(new CreateCustomerCheckoutCommand(
            customerId,
            addressId,
            req.DeliveryOption,
            lines,
            CheckoutSessionSources.AdminPaymentLink,
            adminId,
            DiscountCode: req.DiscountCode), ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToErrorResponse();
    }
}
