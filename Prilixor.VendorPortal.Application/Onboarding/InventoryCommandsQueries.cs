using FluentValidation;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;

namespace Prilixor.VendorPortal.Application.Onboarding;

public sealed record UpsertVendorInventoryCommand(
    string VendorId,
    string ListingId,
    int TotalQuantity,
    int AvailableQuantity,
    int ReservedQuantity,
    int RentedQuantity,
    int BlockedQuantity) : ICommand<VendorInventoryDto>;

public sealed class UpsertVendorInventoryCommandValidator : AbstractValidator<UpsertVendorInventoryCommand>
{
    public UpsertVendorInventoryCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.TotalQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AvailableQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ReservedQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.RentedQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BlockedQuantity).GreaterThanOrEqualTo(0);
    }
}

internal sealed class UpsertVendorInventoryCommandHandler(IVendorOnboardingRepository repository, ICustomerRepository customerRepository)
    : ICommandHandler<UpsertVendorInventoryCommand, VendorInventoryDto>
{
    public async Task<Result<VendorInventoryDto>> Handle(UpsertVendorInventoryCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (InventoryQuantityRules.IsOutOfRange(request.TotalQuantity)
            || InventoryQuantityRules.IsOutOfRange(request.AvailableQuantity)
            || InventoryQuantityRules.IsOutOfRange(request.ReservedQuantity)
            || InventoryQuantityRules.IsOutOfRange(request.RentedQuantity)
            || InventoryQuantityRules.IsOutOfRange(request.BlockedQuantity))
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.inventory.quantity_out_of_range", InventoryQuantityRules.RangeMessage, ErrorCategory.Validation));
        }

        if (request.AvailableQuantity + request.ReservedQuantity + request.RentedQuantity + request.BlockedQuantity > request.TotalQuantity)
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.inventory.invalid_totals", "Inventory bucket sum cannot exceed total quantity.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var reservedHold = await customerRepository.SumReservedOrderQuantityAsync(listingId, cancellationToken);
        var rentedHold = await customerRepository.SumRentedOrderQuantityAsync(listingId, cancellationToken);
        if (request.ReservedQuantity < reservedHold)
        {
            return Result.Failure<VendorInventoryDto>(new Error(
                "vendors.inventory.reserved_below_holds",
                $"Reserved quantity cannot be below {reservedHold} while orders are confirmed or in transit.",
                ErrorCategory.Validation));
        }
        if (request.RentedQuantity < rentedHold)
        {
            return Result.Failure<VendorInventoryDto>(new Error(
                "vendors.inventory.rented_below_holds",
                $"Rented quantity cannot be below {rentedHold} while rentals are active.",
                ErrorCategory.Validation));
        }
        if (request.TotalQuantity < reservedHold + rentedHold + request.BlockedQuantity)
        {
            return Result.Failure<VendorInventoryDto>(new Error(
                "vendors.inventory.total_below_holds",
                "Total quantity cannot be below units already reserved, rented, or blocked.",
                ErrorCategory.Validation));
        }

        var entity = await repository.GetVendorInventoryByListingIdAsync(listingId, cancellationToken)
            ?? new VendorInventory { VendorProductListingId = listingId };

        var wasOutOfStock = entity.AvailableQuantity <= 0;
        var isNowAvailable = request.AvailableQuantity > 0;

        entity.TotalQuantity = request.TotalQuantity;
        entity.AvailableQuantity = request.AvailableQuantity;
        entity.ReservedQuantity = request.ReservedQuantity;
        entity.RentedQuantity = request.RentedQuantity;
        entity.BlockedQuantity = request.BlockedQuantity;

        await repository.UpsertVendorInventoryAsync(entity, cancellationToken);

        // Keep the listing's static quantity column in sync with the total inventory
        if (listing.AvailableQuantity != request.TotalQuantity)
        {
            listing.AvailableQuantity = request.TotalQuantity;
            await repository.UpdateVendorProductListingAsync(listing, cancellationToken);
        }

        if (wasOutOfStock && isNowAvailable)
        {
            var customerIds = await customerRepository.GetCustomersByFavoriteListingAsync(listingId, cancellationToken);
            foreach (var cid in customerIds)
            {
                var notification = new Prilixor.VendorPortal.Domain.Customers.CustomerNotification
                {
                    CustomerId = cid,
                    NotificationType = "back_in_stock",
                    Title = "A favorite item is back in stock!",
                    Body = $"Good news! {listing.ListingTitle} from your favorites is now available to rent."
                };
                await customerRepository.AddCustomerNotificationAsync(notification, cancellationToken);
            }
            await customerRepository.SaveChangesAsync(cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorInventoryDto(
            entity.Id.ToString(),
            entity.VendorProductListingId.ToString(),
            entity.TotalQuantity,
            entity.AvailableQuantity,
            entity.ReservedQuantity,
            entity.RentedQuantity,
            entity.BlockedQuantity));
    }
}

public sealed record GetVendorInventoryQuery(string VendorId, string ListingId) : IQuery<VendorInventoryDto>;

internal sealed class GetVendorInventoryQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetVendorInventoryQuery, VendorInventoryDto>
{
    public async Task<Result<VendorInventoryDto>> Handle(GetVendorInventoryQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorInventoryDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var entity = await repository.GetVendorInventoryByListingIdAsync(listingId, cancellationToken);
        if (entity is null)
        {
            // Instead of failing with NotFound, return a default inventory record matching the listing's available quantity
            return Result.Success(new VendorInventoryDto(
                Guid.Empty.ToString(),
                listingId.ToString(),
                listing.AvailableQuantity,
                listing.AvailableQuantity,
                0,
                0,
                0));
        }

        return Result.Success(new VendorInventoryDto(
            entity.Id.ToString(),
            entity.VendorProductListingId.ToString(),
            entity.TotalQuantity,
            entity.AvailableQuantity,
            entity.ReservedQuantity,
            entity.RentedQuantity,
            entity.BlockedQuantity));
    }
}

public sealed record AddVendorInventoryMovementCommand(
    string VendorId,
    string ListingId,
    string MovementType,
    int Quantity,
    string? ReferenceType,
    string? ReferenceId,
    string? Notes) : ICommand<VendorInventoryMovementDto>;

public sealed class AddVendorInventoryMovementCommandValidator : AbstractValidator<AddVendorInventoryMovementCommand>
{
    private static readonly string[] AllowedMovementTypes =
    [
        "stock_added",
        "stock_removed",
        "reserved",
        "reservation_released",
        "rented",
        "returned",
        "blocked",
        "unblocked",
        "corrected",
        "in",
        "out",
        "released"
    ];

    public AddVendorInventoryMovementCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.MovementType)
            .NotEmpty()
            .MaximumLength(40)
            .Must(x => AllowedMovementTypes.Contains(x.Trim().ToLowerInvariant()))
            .WithMessage("Movement type is invalid.");
        RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(InventoryQuantityRules.MaxQuantity)
            .WithMessage(InventoryQuantityRules.MovementRangeMessage);
    }
}

internal sealed class AddVendorInventoryMovementCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<AddVendorInventoryMovementCommand, VendorInventoryMovementDto>
{
    public async Task<Result<VendorInventoryMovementDto>> Handle(AddVendorInventoryMovementCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorInventoryMovementDto>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorInventoryMovementDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var inventory = await repository.GetVendorInventoryByListingIdAsync(listingId, cancellationToken);
        if (inventory is null)
        {
            return Result.Failure<VendorInventoryMovementDto>(new Error("vendors.inventory.not_found", "Vendor inventory not found.", ErrorCategory.NotFound));
        }

        if (request.Quantity <= 0 || request.Quantity > InventoryQuantityRules.MaxQuantity)
        {
            return Result.Failure<VendorInventoryMovementDto>(new Error("vendors.inventory.quantity_out_of_range", InventoryQuantityRules.MovementRangeMessage, ErrorCategory.Validation));
        }

        Guid? referenceId = null;
        if (!string.IsNullOrWhiteSpace(request.ReferenceId))
        {
            if (!Guid.TryParse(request.ReferenceId, out var parsedReferenceId))
            {
                return Result.Failure<VendorInventoryMovementDto>(new Error("vendors.inventory.invalid_reference_id", "Reference id must be a valid UUID.", ErrorCategory.Validation));
            }

            referenceId = parsedReferenceId;
        }

        var movement = new VendorInventoryMovement
        {
            VendorInventoryId = inventory.Id,
            MovementType = NormalizeMovementType(request.MovementType),
            Quantity = request.Quantity,
            ReferenceType = request.ReferenceType,
            ReferenceId = referenceId,
            Notes = request.Notes,
            EventAt = DateTimeOffset.UtcNow
        };

        await repository.AddVendorInventoryMovementAsync(movement, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorInventoryMovementDto(
            movement.Id.ToString(),
            movement.VendorInventoryId.ToString(),
            movement.MovementType,
            movement.Quantity,
            movement.ReferenceType,
            movement.ReferenceId?.ToString(),
            movement.Notes,
            movement.EventAt));
    }

    private static string NormalizeMovementType(string movementType)
    {
        var normalized = movementType.Trim().ToLowerInvariant();
        return normalized switch
        {
            "in" => "stock_added",
            "out" => "stock_removed",
            "released" => "reservation_released",
            _ => normalized
        };
    }

    private static DateTimeOffset ToSafeCreatedAt(DateTime createdOnUtc)
    {
        if (createdOnUtc <= DateTime.MinValue.AddDays(1))
        {
            return DateTimeOffset.UtcNow;
        }

        var utc = DateTime.SpecifyKind(createdOnUtc, DateTimeKind.Utc);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

public sealed record GetVendorInventoryMovementsQuery(string VendorId, string ListingId) : IQuery<List<VendorInventoryMovementDto>>;

internal sealed class GetVendorInventoryMovementsQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetVendorInventoryMovementsQuery, List<VendorInventoryMovementDto>>
{
    public async Task<Result<List<VendorInventoryMovementDto>>> Handle(GetVendorInventoryMovementsQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<List<VendorInventoryMovementDto>>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<List<VendorInventoryMovementDto>>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var inventory = await repository.GetVendorInventoryByListingIdAsync(listingId, cancellationToken);
        if (inventory is null)
        {
            return Result.Success(new List<VendorInventoryMovementDto>());
        }

        var rows = await repository.GetVendorInventoryMovementsAsync(inventory.Id, cancellationToken);
        var result = rows.Select(x => new VendorInventoryMovementDto(
            x.Id.ToString(),
            x.VendorInventoryId.ToString(),
            x.MovementType,
            x.Quantity,
            x.ReferenceType,
            x.ReferenceId?.ToString(),
            x.Notes,
            x.EventAt)).ToList();

        return Result.Success(result);
    }

    private static DateTimeOffset ToSafeCreatedAt(DateTime createdOnUtc)
    {
        if (createdOnUtc <= DateTime.MinValue.AddDays(1))
        {
            return DateTimeOffset.UtcNow;
        }

        var utc = DateTime.SpecifyKind(createdOnUtc, DateTimeKind.Utc);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

// -----------------------------------------------------------------------
// Variant-Level (SKU-Level) Inventory — Chemicals only
// -----------------------------------------------------------------------

public sealed record GetVariantInventoryQuery(
    string VendorId,
    string ListingId) : IQuery<List<VendorVariantInventoryDto>>;

internal sealed class GetVariantInventoryQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetVariantInventoryQuery, List<VendorVariantInventoryDto>>
{
    public async Task<Result<List<VendorVariantInventoryDto>>> Handle(GetVariantInventoryQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
            return Result.Failure<List<VendorVariantInventoryDto>>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
            return Result.Failure<List<VendorVariantInventoryDto>>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));

        var rows = await repository.GetVariantInventoryByListingIdAsync(listingId, cancellationToken);
        var product = await repository.GetProductByIdAsync(listing.ProductId, cancellationToken);
        var variants = (product?.Variants ?? [])
            .Where(v => v.IsActive)
            .OrderBy(v => v.SizeValue)
            .ToList();

        // Always surface every packaging size so vendors can set stock even before a row exists.
        if (variants.Count > 0)
        {
            var byVariant = rows.ToDictionary(x => x.ProductVariantId);
            var result = variants.Select(v =>
            {
                byVariant.TryGetValue(v.Id, out var stock);
                return new VendorVariantInventoryDto(
                    stock?.Id.ToString() ?? Guid.Empty.ToString(),
                    listingId.ToString(),
                    v.Id.ToString(),
                    v.Sku,
                    v.SizeValue,
                    v.SizeUnit,
                    stock?.TotalQuantity ?? 0,
                    stock?.AvailableQuantity ?? 0,
                    stock?.ReservedQuantity ?? 0);
            }).ToList();
            return Result.Success(result);
        }

        var fallback = rows.Select(x => new VendorVariantInventoryDto(
            x.Id.ToString(),
            x.VendorProductListingId.ToString(),
            x.ProductVariantId.ToString(),
            x.ProductVariant.Sku,
            x.ProductVariant.SizeValue,
            x.ProductVariant.SizeUnit,
            x.TotalQuantity,
            x.AvailableQuantity,
            x.ReservedQuantity)).ToList();

        return Result.Success(fallback);
    }
}

public sealed record UpsertVariantInventoryCommand(
    string VendorId,
    string ListingId,
    List<UpsertVariantInventoryItemDto> Items) : ICommand<List<VendorVariantInventoryDto>>;

public sealed class UpsertVariantInventoryCommandValidator : AbstractValidator<UpsertVariantInventoryCommand>
{
    public UpsertVariantInventoryCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.Items).NotNull();
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductVariantId).NotEmpty();
            item.RuleFor(i => i.TotalQuantity).GreaterThanOrEqualTo(0);
        });
    }
}

internal sealed class UpsertVariantInventoryCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<UpsertVariantInventoryCommand, List<VendorVariantInventoryDto>>
{
    public async Task<Result<List<VendorVariantInventoryDto>>> Handle(UpsertVariantInventoryCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
            return Result.Failure<List<VendorVariantInventoryDto>>(new Error("vendors.inventory.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
            return Result.Failure<List<VendorVariantInventoryDto>>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));

        // Load existing rows for this listing (includes ProductVariant for response mapping)
        var existing = await repository.GetVariantInventoryByListingIdAsync(listingId, cancellationToken);

        foreach (var item in request.Items)
        {
            if (!Guid.TryParse(item.ProductVariantId, out var variantId))
                continue;

            if (InventoryQuantityRules.IsOutOfRange(item.TotalQuantity))
            {
                return Result.Failure<List<VendorVariantInventoryDto>>(new Error("vendors.inventory.quantity_out_of_range", InventoryQuantityRules.RangeMessage, ErrorCategory.Validation));
            }

            var row = existing.FirstOrDefault(x => x.ProductVariantId == variantId);
            if (row is null)
            {
                row = new VendorVariantInventory
                {
                    Id = Guid.CreateVersion7(),
                    VendorProductListingId = listingId,
                    ProductVariantId = variantId,
                };
                existing.Add(row);
            }

            row.TotalQuantity = item.TotalQuantity;
            // Available = Total minus any already-reserved units (preserve reservations)
            row.AvailableQuantity = Math.Max(0, item.TotalQuantity - row.ReservedQuantity);

            await repository.UpsertVariantInventoryAsync(row, cancellationToken);
        }

        // Re-read from DB after upserts — in-memory list can diverge from tracked entities.
        var persistedVariants = await repository.GetVariantInventoryByListingIdAsync(listingId, cancellationToken);
        var totalAvailable = persistedVariants.Sum(x => x.AvailableQuantity);
        var totalStock = persistedVariants.Sum(x => x.TotalQuantity);
        var totalReserved = persistedVariants.Sum(x => x.ReservedQuantity);

        listing.AvailableQuantity = totalAvailable;
        await repository.UpdateVendorProductListingAsync(listing, cancellationToken);

        var inventory = await repository.GetVendorInventoryByListingIdAsync(listingId, cancellationToken);
        if (inventory is null)
        {
            inventory = new VendorInventory
            {
                Id = Guid.CreateVersion7(),
                VendorProductListingId = listingId,
                TotalQuantity = totalStock,
                AvailableQuantity = totalAvailable,
                ReservedQuantity = totalReserved,
                RentedQuantity = 0,
                BlockedQuantity = 0,
            };
        }
        else
        {
            inventory.AvailableQuantity = totalAvailable;
            inventory.TotalQuantity = totalStock;
            inventory.ReservedQuantity = totalReserved;
            // Chemicals are not rented as equipment units — keep blocked as-is, clear rented drift.
            inventory.RentedQuantity = 0;
        }

        await repository.UpsertVendorInventoryAsync(inventory, cancellationToken);

        // Stock upserts Include ProductVariant; never let those catalog rows be UPDATEd (0-row concurrency).
        repository.DiscardTrackedProductVariantChanges();

        // Single save — avoids concurrency issues from re-updating already-saved tracked entities.
        await repository.SaveChangesAsync(cancellationToken);

        var refreshed = await repository.GetVariantInventoryByListingIdAsync(listingId, cancellationToken);
        var result = refreshed.Select(x => new VendorVariantInventoryDto(
            x.Id.ToString(),
            x.VendorProductListingId.ToString(),
            x.ProductVariantId.ToString(),
            x.ProductVariant.Sku,
            x.ProductVariant.SizeValue,
            x.ProductVariant.SizeUnit,
            x.TotalQuantity,
            x.AvailableQuantity,
            x.ReservedQuantity)).ToList();

        return Result.Success(result);
    }
}
