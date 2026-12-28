using FluentValidation;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using OfficeOpenXml;

namespace Prilixor.VendorPortal.Application.Onboarding;

public sealed record CreateProductCategoryCommand(
    string CategoryName,
    bool PrescriptionRequired,
    bool DepositRequired,
    bool InstallationRequired,
    bool IsChemical,
    bool IsActive,
    bool EmergencySupportEnabled = false) : ICommand<ProductCategoryDto>;

public sealed class CreateProductCategoryCommandValidator : AbstractValidator<CreateProductCategoryCommand>
{
    public CreateProductCategoryCommandValidator()
    {
        RuleFor(x => x.CategoryName).NotEmpty().MaximumLength(150);
    }
}

internal sealed class CreateProductCategoryCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<CreateProductCategoryCommand, ProductCategoryDto>
{
    public async Task<Result<ProductCategoryDto>> Handle(CreateProductCategoryCommand request, CancellationToken cancellationToken)
    {
        var entity = new ProductCategory
        {
            CategoryName = request.CategoryName,
            PrescriptionRequired = request.PrescriptionRequired,
            DepositRequired = request.DepositRequired,
            InstallationRequired = request.InstallationRequired,
            IsChemical = request.IsChemical,
            IsActive = request.IsActive,
            EmergencySupportEnabled = request.EmergencySupportEnabled
        };

        await repository.AddProductCategoryAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new ProductCategoryDto(
            entity.Id.ToString(),
            entity.CategoryName,
            entity.PrescriptionRequired,
            entity.DepositRequired,
            entity.InstallationRequired,
            entity.IsChemical,
            entity.IsActive,
            entity.EmergencySupportEnabled));
    }
}

public sealed record GetProductCategoriesQuery : IQuery<List<ProductCategoryDto>>;

internal sealed class GetProductCategoriesQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetProductCategoriesQuery, List<ProductCategoryDto>>
{
    public async Task<Result<List<ProductCategoryDto>>> Handle(GetProductCategoriesQuery request, CancellationToken cancellationToken)
    {
        var rows = await repository.GetProductCategoriesAsync(cancellationToken);
        var result = rows.Select(x => new ProductCategoryDto(
            x.Id.ToString(),
            x.CategoryName,
            x.PrescriptionRequired,
            x.DepositRequired,
            x.InstallationRequired,
            x.IsChemical,
            x.IsActive,
            x.EmergencySupportEnabled)).ToList();

        return Result.Success(result);
    }
}

public sealed record CreateOrUpdateProductVariantDto(
    string? Id,
    string Sku,
    decimal SizeValue,
    string SizeUnit,
    decimal VendorPrice,
    decimal BuyPrice,
    bool IsActive);

public sealed record CreateOrUpdateProductRentalPricingPlanDto(
    string? Id,
    string DurationLabel,
    int DurationDays,
    decimal NormalPrice,
    string DiscountType,
    decimal DiscountValue,
    decimal FinalRentalPrice,
    bool IsRecommended,
    bool IsActive,
    int SortOrder,
    string? RentalDurationMasterId = null,
    decimal BillingCycles = 0,
    string? RentalDurationIconId = null,
    string? IconUrl = null,
    string? IconThumbnailUrl = null,
    string? ValueTier = null,
    string? IconName = null,
    bool ResetToAutomatic = false);

public sealed record CreateProductCommand(
    string CategoryId,
    string ProductName,
    string? BrandName,
    string? ModelName,
    string? ShortDescription,
    string? LongDescription,
    decimal DailyRent,
    decimal WeeklyRent,
    decimal MonthlyRent,
    decimal SecurityDeposit,
    decimal? BuyPrice,
    decimal VendorDailyRent,
    decimal VendorWeeklyRent,
    decimal VendorMonthlyRent,
    decimal VendorSecurityDeposit,
    decimal? VendorBuyPrice,
    decimal GstPercent,
    bool IsRentEnabled,
    bool IsBuyEnabled,
    bool IsActive,
    List<CreateOrUpdateProductVariantDto>? Variants = null,
    List<CreateOrUpdateProductRentalPricingPlanDto>? RentalPricingPlans = null,
    string? CasNumber = null,
    string? ChemicalFormula = null,
    decimal? PurityPercentage = null,
    decimal? MolecularWeight = null,
    string? BaseUnit = null,
    string? SdsDocumentUrl = null,
    string? CoaDocumentUrl = null,
    int? MinimumRentalDays = null,
    bool? EmergencySupport = null) : ICommand<ProductDto>;

public sealed class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.DailyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.WeeklyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MonthlyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.SecurityDeposit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BuyPrice).GreaterThanOrEqualTo(0).When(x => x.BuyPrice.HasValue);
        RuleFor(x => x.GstPercent).GreaterThanOrEqualTo(0).LessThanOrEqualTo(100);
        RuleFor(x => x.DailyRent)
            .GreaterThan(0)
            .When(x => x.IsRentEnabled)
            .WithErrorCode(RentalPricingEngine.DailyRateRequiredCode)
            .WithMessage(RentalPricingEngine.DailyRateRequiredMessage);
        RuleFor(x => x.MinimumRentalDays)
            .InclusiveBetween(1, 3650)
            .When(x => x.MinimumRentalDays.HasValue);
    }
}

internal sealed class CreateProductCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver,
    IRentalPricingService rentalPricingService)
    : ICommandHandler<CreateProductCommand, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.CategoryId, out var categoryId))
        {
            return Result.Failure<ProductDto>(new Error("products.invalid_category_id", "Category id must be a valid UUID.", ErrorCategory.Validation));
        }

        var category = await repository.GetProductCategoryByIdAsync(categoryId, cancellationToken);
        if (category is null)
        {
            return Result.Failure<ProductDto>(new Error("products.category_not_found", "Product category not found.", ErrorCategory.NotFound));
        }

        var entity = new Product
        {
            Id = Guid.CreateVersion7(),
            CategoryId = categoryId,
            ProductName = request.ProductName,
            BrandName = request.BrandName,
            ModelName = request.ModelName,
            ShortDescription = request.ShortDescription,
            LongDescription = request.LongDescription,
            DailyRent = request.DailyRent,
            WeeklyRent = request.WeeklyRent,
            MonthlyRent = request.MonthlyRent,
            SecurityDeposit = request.SecurityDeposit,
            BuyPrice = request.BuyPrice,
            VendorDailyRent = request.VendorDailyRent,
            VendorWeeklyRent = request.VendorWeeklyRent,
            VendorMonthlyRent = request.VendorMonthlyRent,
            VendorSecurityDeposit = request.VendorSecurityDeposit,
            VendorBuyPrice = request.VendorBuyPrice,
            GstPercent = request.GstPercent,
            IsRentEnabled = request.IsRentEnabled,
            IsBuyEnabled = request.IsBuyEnabled,
            IsActive = request.IsActive,
            MinimumRentalDays = RentalPricingEngine.NormalizeMinimumRentalDays(request.MinimumRentalDays),
            EmergencySupport = request.EmergencySupport
        };

        if (request.Variants != null && request.Variants.Count > 0)
        {
            entity.Variants = request.Variants.Select(v => new ProductVariant
            {
                Id = string.IsNullOrEmpty(v.Id) ? Guid.CreateVersion7() : Guid.Parse(v.Id),
                ProductId = entity.Id,
                Sku = v.Sku,
                SizeValue = v.SizeValue,
                SizeUnit = v.SizeUnit,
                VendorPrice = v.VendorPrice,
                BuyPrice = v.BuyPrice,
                IsActive = v.IsActive
            }).ToList();
        }

        if (request.RentalPricingPlans != null && request.RentalPricingPlans.Count > 0)
        {
            ProductRentalPricingPlanSync.Apply(entity, request.RentalPricingPlans);
        }

        if (entity.IsRentEnabled)
        {
            var durationMasters = await repository.GetRentalDurationMastersAsync(activeOnly: true, cancellationToken);
            var pricing = rentalPricingService.ApplyAutomaticPricing(entity, durationMasters);
            if (pricing.IsFailure)
            {
                return Result.Failure<ProductDto>(pricing.Errors);
            }
        }

        var hasChemicalFields = !string.IsNullOrWhiteSpace(request.CasNumber)
            || !string.IsNullOrWhiteSpace(request.ChemicalFormula)
            || !string.IsNullOrWhiteSpace(request.BaseUnit)
            || request.PurityPercentage.HasValue
            || request.MolecularWeight.HasValue
            || !string.IsNullOrWhiteSpace(request.SdsDocumentUrl)
            || !string.IsNullOrWhiteSpace(request.CoaDocumentUrl);

        // Chemical categories must always get a ChemicalProperty row — UI filters chemicals by these fields.
        if (category.IsChemical || hasChemicalFields)
        {
            entity.ChemicalProperty = new ChemicalProperty
            {
                Id = Guid.CreateVersion7(),
                ProductId = entity.Id,
                CasNumber = string.IsNullOrWhiteSpace(request.CasNumber) ? null : request.CasNumber.Trim(),
                ChemicalFormula = string.IsNullOrWhiteSpace(request.ChemicalFormula) ? null : request.ChemicalFormula.Trim(),
                PurityPercentage = request.PurityPercentage,
                MolecularWeight = request.MolecularWeight,
                BaseUnit = string.IsNullOrWhiteSpace(request.BaseUnit) ? "Kg" : request.BaseUnit.Trim(),
                SdsDocumentUrl = string.IsNullOrWhiteSpace(request.SdsDocumentUrl) ? null : request.SdsDocumentUrl.Trim(),
                CoaDocumentUrl = string.IsNullOrWhiteSpace(request.CoaDocumentUrl) ? null : request.CoaDocumentUrl.Trim()
            };
        }

        await repository.AddProductAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        var liveIcons = RentalDurationIconLiveResolve.ToLookup(
            await repository.GetRentalDurationIconsAsync(activeOnly: false, cancellationToken));

        return Result.Success(new ProductDto(
            entity.Id.ToString(),
            entity.CategoryId.ToString(),
            entity.ProductName,
            entity.BrandName,
            entity.ModelName,
            entity.ShortDescription,
            entity.LongDescription,
            entity.DailyRent,
            entity.WeeklyRent,
            entity.MonthlyRent,
            entity.SecurityDeposit,
            entity.BuyPrice,
            entity.VendorDailyRent,
            entity.VendorWeeklyRent,
            entity.VendorMonthlyRent,
            entity.VendorSecurityDeposit,
            entity.VendorBuyPrice,
            entity.GstPercent,
            entity.IsRentEnabled,
            entity.IsBuyEnabled,
            entity.IsActive,
            [],
            entity.Variants?.Select(v => new ProductVariantDto(
                v.Id.ToString(),
                v.ProductId.ToString(),
                v.Sku,
                v.SizeValue,
                v.SizeUnit,
                v.VendorPrice,
                v.BuyPrice,
                v.IsActive)).ToList() ?? [],
            entity.ChemicalProperty?.CasNumber,
            entity.ChemicalProperty?.ChemicalFormula,
            entity.ChemicalProperty?.PurityPercentage,
            entity.ChemicalProperty?.MolecularWeight,
            entity.ChemicalProperty?.BaseUnit,
            entity.ChemicalProperty?.SdsDocumentUrl,
            entity.ChemicalProperty?.CoaDocumentUrl,
            0,
            ProductRentalPricingPlanSync.ToDtos(entity.RentalPricingPlans, fileUrlResolver, liveIcons),
            ProductCatalogDocuments.ToDtos(entity, fileUrlResolver),
            entity.MinimumRentalDays,
            entity.EmergencySupport));
    }
}

public sealed record GetProductsQuery(string? CategoryId) : IQuery<List<ProductDto>>;

internal sealed class GetProductsQueryHandler(
    IVendorOnboardingRepository repository,
    ICustomerRepository customerRepository,
    IVendorFileUrlResolver fileUrlResolver,
    Microsoft.Extensions.Options.IOptions<Domain.Options.RentalPricingOptions> rentalPricingOptions)
    : IQueryHandler<GetProductsQuery, List<ProductDto>>
{
    public async Task<Result<List<ProductDto>>> Handle(GetProductsQuery request, CancellationToken cancellationToken)
    {
        Guid? categoryId = null;
        if (!string.IsNullOrWhiteSpace(request.CategoryId))
        {
            if (!Guid.TryParse(request.CategoryId, out var parsedCategoryId))
            {
                return Result.Failure<List<ProductDto>>(new Error("products.invalid_category_id", "Category id must be a valid UUID.", ErrorCategory.Validation));
            }

            categoryId = parsedCategoryId;
        }

        var rows = await repository.GetProductsAsync(categoryId, cancellationToken);

        var productIds = rows.Select(x => x.Id).ToList();
        var favoriteCounts = new Dictionary<Guid, int>();
        if (productIds.Any())
        {
            favoriteCounts = await customerRepository.GetFavoriteCountsByProductsAsync(cancellationToken);
        }

        var liveIcons = RentalDurationIconLiveResolve.ToLookup(
            await repository.GetRentalDurationIconsAsync(activeOnly: false, cancellationToken));
        var durationMasters = await repository.GetRentalDurationMastersAsync(activeOnly: true, cancellationToken);
        var pricingOptions = rentalPricingOptions.Value;

        var result = rows.Select(x => new ProductDto(
            x.Id.ToString(),
            x.CategoryId.ToString(),
            x.ProductName,
            x.BrandName,
            x.ModelName,
            x.ShortDescription,
            x.LongDescription,
            x.DailyRent,
            x.WeeklyRent,
            x.MonthlyRent,
            x.SecurityDeposit,
            x.BuyPrice,
            x.VendorDailyRent,
            x.VendorWeeklyRent,
            x.VendorMonthlyRent,
            x.VendorSecurityDeposit,
            x.VendorBuyPrice,
            x.GstPercent,
            x.IsRentEnabled,
            x.IsBuyEnabled,
            x.IsActive,
            x.ProductImages?.Where(i => !i.IsDeleted).Select(i => new ProductImageDto(
                i.Id.ToString(),
                i.ProductId.ToString(),
                fileUrlResolver.Resolve(i.ImageUrl),
                i.DisplayOrder,
                i.IsPrimary,
                string.IsNullOrWhiteSpace(i.ThumbnailUrl) ? null : fileUrlResolver.Resolve(i.ThumbnailUrl))).ToList() ?? [],
            x.Variants?.Select(v => new ProductVariantDto(
                v.Id.ToString(),
                v.ProductId.ToString(),
                v.Sku,
                v.SizeValue,
                v.SizeUnit,
                v.VendorPrice,
                v.BuyPrice,
                v.IsActive)).ToList() ?? [],
            x.ChemicalProperty?.CasNumber,
            x.ChemicalProperty?.ChemicalFormula,
            x.ChemicalProperty?.PurityPercentage,
            x.ChemicalProperty?.MolecularWeight,
            x.ChemicalProperty?.BaseUnit,
            x.ChemicalProperty?.SdsDocumentUrl,
            x.ChemicalProperty?.CoaDocumentUrl,
            favoriteCounts.GetValueOrDefault(x.Id, 0),
            ProductRentalPricingPlanSync.ToProjectedDtos(x, durationMasters, pricingOptions, fileUrlResolver, liveIcons),
            ProductCatalogDocuments.ToDtos(x, fileUrlResolver),
            x.MinimumRentalDays,
            x.EmergencySupport)).ToList();

        return Result.Success(result);
    }
}

public sealed record AddProductImageCommand(
    string ProductId,
    string ImageUrl,
    int DisplayOrder,
    bool IsPrimary,
    string? ThumbnailUrl = null) : ICommand<ProductImageDto>;

public sealed class AddProductImageCommandValidator : AbstractValidator<AddProductImageCommand>
{
    public AddProductImageCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.ImageUrl).NotEmpty();
        RuleFor(x => x.DisplayOrder).GreaterThan(0);
    }
}

internal sealed class AddProductImageCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : ICommandHandler<AddProductImageCommand, ProductImageDto>
{
    public async Task<Result<ProductImageDto>> Handle(AddProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId))
        {
            return Result.Failure<ProductImageDto>(new Error("products.invalid_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure<ProductImageDto>(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        if (request.IsPrimary)
        {
            var existingImages = await repository.GetProductImagesAsync(productId, cancellationToken);
            var hadPrimary = existingImages.Any(i => i.IsPrimary);
            foreach (var img in existingImages.Where(i => i.IsPrimary))
            {
                img.IsPrimary = false;
                await repository.UpdateProductImageAsync(img, cancellationToken);
            }

            if (hadPrimary)
            {
                await repository.SaveChangesAsync(cancellationToken);
            }
        }

        var entity = new ProductImage
        {
            Id = Guid.CreateVersion7(),
            ProductId = productId,
            ImageUrl = request.ImageUrl,
            ThumbnailUrl = string.IsNullOrWhiteSpace(request.ThumbnailUrl) ? null : request.ThumbnailUrl.Trim(),
            DisplayOrder = request.DisplayOrder,
            IsPrimary = request.IsPrimary
        };

        await repository.AddProductImageAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new ProductImageDto(
            entity.Id.ToString(),
            entity.ProductId.ToString(),
            fileUrlResolver.Resolve(entity.ImageUrl),
            entity.DisplayOrder,
            entity.IsPrimary,
            string.IsNullOrWhiteSpace(entity.ThumbnailUrl) ? null : fileUrlResolver.Resolve(entity.ThumbnailUrl)));
    }
}

public sealed record GetProductImagesQuery(string ProductId) : IQuery<List<ProductImageDto>>;

internal sealed class GetProductImagesQueryHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetProductImagesQuery, List<ProductImageDto>>
{
    public async Task<Result<List<ProductImageDto>>> Handle(GetProductImagesQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId))
        {
            return Result.Failure<List<ProductImageDto>>(new Error("products.invalid_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure<List<ProductImageDto>>(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var rows = await repository.GetProductImagesAsync(productId, cancellationToken);
        var result = rows.Select(x => new ProductImageDto(
            x.Id.ToString(),
            x.ProductId.ToString(),
            fileUrlResolver.Resolve(x.ImageUrl),
            x.DisplayOrder,
            x.IsPrimary,
            string.IsNullOrWhiteSpace(x.ThumbnailUrl) ? null : fileUrlResolver.Resolve(x.ThumbnailUrl))).ToList();

        return Result.Success(result);
    }
}

public sealed record DeleteProductImageCommand(string ProductId, string ImageId) : ICommand;

public sealed class DeleteProductImageCommandValidator : AbstractValidator<DeleteProductImageCommand>
{
    public DeleteProductImageCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.ImageId).NotEmpty();
    }
}

internal sealed class DeleteProductImageCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<DeleteProductImageCommand>
{
    public async Task<Result> Handle(DeleteProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId)
            || !Guid.TryParse(request.ImageId, out var imageId))
        {
            return Result.Failure(new Error("products.image.invalid_id", "Product/image id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var image = await repository.GetProductImageByIdAsync(productId, imageId, cancellationToken);
        if (image is null)
        {
            return Result.Failure(new Error("products.image.not_found", "Product image not found.", ErrorCategory.NotFound));
        }

        await uploadStorage.DeleteStoredFileAsync(image.ImageUrl, cancellationToken);
        if (!string.IsNullOrWhiteSpace(image.ThumbnailUrl))
            await uploadStorage.DeleteStoredFileAsync(image.ThumbnailUrl, cancellationToken);

        var wasPrimary = image.IsPrimary;
        image.IsDeleted = true;
        image.DeletedAt = DateTimeOffset.UtcNow;
        image.IsPrimary = false;
        await repository.UpdateProductImageAsync(image, cancellationToken);

        if (wasPrimary)
        {
            await repository.SaveChangesAsync(cancellationToken);

            var remaining = await repository.GetProductImagesAsync(productId, cancellationToken);
            var fallback = remaining
                .Where(x => x.Id != imageId)
                .OrderBy(x => x.DisplayOrder)
                .FirstOrDefault();

            if (fallback is not null && !fallback.IsPrimary)
            {
                fallback.IsPrimary = true;
                await repository.UpdateProductImageAsync(fallback, cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record AddProductDocumentCommand(
    string ProductId,
    string DocumentType,
    string FileUrl) : ICommand<ProductDocumentDto>;

public sealed class AddProductDocumentCommandValidator : AbstractValidator<AddProductDocumentCommand>
{
    public AddProductDocumentCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.DocumentType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.FileUrl).NotEmpty();
    }
}

internal sealed class AddProductDocumentCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<AddProductDocumentCommand, ProductDocumentDto>
{
    public async Task<Result<ProductDocumentDto>> Handle(AddProductDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId))
        {
            return Result.Failure<ProductDocumentDto>(new Error("products.invalid_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure<ProductDocumentDto>(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var documentType = request.DocumentType.Trim();
        var existing = await repository.GetProductDocumentsAsync(productId, cancellationToken);
        foreach (var old in existing.Where(d =>
                     string.Equals(d.DocumentType, documentType, StringComparison.OrdinalIgnoreCase)))
        {
            await uploadStorage.DeleteStoredFileAsync(old.FileUrl, cancellationToken);
            old.IsDeleted = true;
            old.DeletedAt = DateTimeOffset.UtcNow;
            await repository.UpdateProductDocumentAsync(old, cancellationToken);
        }

        var entity = new ProductDocument
        {
            Id = Guid.CreateVersion7(),
            ProductId = productId,
            DocumentType = documentType,
            FileUrl = request.FileUrl.Trim()
        };

        await repository.AddProductDocumentAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new ProductDocumentDto(
            entity.Id.ToString(),
            entity.ProductId.ToString(),
            entity.DocumentType,
            fileUrlResolver.Resolve(entity.FileUrl)));
    }
}

public sealed record GetProductDocumentsQuery(string ProductId) : IQuery<List<ProductDocumentDto>>;

internal sealed class GetProductDocumentsQueryHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetProductDocumentsQuery, List<ProductDocumentDto>>
{
    public async Task<Result<List<ProductDocumentDto>>> Handle(GetProductDocumentsQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId))
        {
            return Result.Failure<List<ProductDocumentDto>>(new Error("products.invalid_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure<List<ProductDocumentDto>>(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var rows = await repository.GetProductDocumentsAsync(productId, cancellationToken);
        var result = rows.Select(x => new ProductDocumentDto(
            x.Id.ToString(),
            x.ProductId.ToString(),
            x.DocumentType,
            fileUrlResolver.Resolve(x.FileUrl))).ToList();

        return Result.Success(result);
    }
}

public sealed record DeleteProductDocumentCommand(string ProductId, string DocumentId) : ICommand;

public sealed class DeleteProductDocumentCommandValidator : AbstractValidator<DeleteProductDocumentCommand>
{
    public DeleteProductDocumentCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.DocumentId).NotEmpty();
    }
}

internal sealed class DeleteProductDocumentCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<DeleteProductDocumentCommand>
{
    public async Task<Result> Handle(DeleteProductDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId)
            || !Guid.TryParse(request.DocumentId, out var documentId))
        {
            return Result.Failure(new Error("products.document.invalid_id", "Product/document id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var document = await repository.GetProductDocumentByIdAsync(productId, documentId, cancellationToken);
        if (document is null)
        {
            return Result.Failure(new Error("products.document.not_found", "Product document not found.", ErrorCategory.NotFound));
        }

        await uploadStorage.DeleteStoredFileAsync(document.FileUrl, cancellationToken);

        document.IsDeleted = true;
        document.DeletedAt = DateTimeOffset.UtcNow;
        await repository.UpdateProductDocumentAsync(document, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record UpsertVendorProductListingCommand(
    string VendorId,
    string? ListingId,
    string ProductId,
    string ListingTitle,
    int AvailableQuantity,
    string ListingStatus) : ICommand<VendorProductListingDto>;

public sealed class UpsertVendorProductListingCommandValidator : AbstractValidator<UpsertVendorProductListingCommand>
{
    private static readonly string[] AllowedListingStatuses =
    [
        "draft",
        "submitted",
        "under_review",
        "approved",
        "rejected",
        "inactive",
        "blocked",
        "active"
    ];

    public UpsertVendorProductListingCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ProductId).NotEmpty();
        // ListingTitle is optional from clients — server always sets it from Product.ProductName.
        RuleFor(x => x.ListingTitle).MaximumLength(255);
        RuleFor(x => x.AvailableQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ListingStatus)
            .NotEmpty()
            .MaximumLength(30)
            .Must(status => AllowedListingStatuses.Contains(status.Trim().ToLowerInvariant()))
            .WithMessage("Listing status is invalid.");
    }
}

internal sealed class UpsertVendorProductListingCommandHandler(
    IVendorOnboardingRepository repository,
    ICustomerRepository customerRepository)
    : ICommandHandler<UpsertVendorProductListingCommand, VendorProductListingDto>
{
    public async Task<Result<VendorProductListingDto>> Handle(UpsertVendorProductListingCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.ProductId, out var productId))
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.invalid_product_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var vendor = await repository.GetVendorByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.not_found", "Vendor not found.", ErrorCategory.NotFound));
        }

        // Check if vendor account is pending
        if (vendor.AccountStatus?.ToLowerInvariant() == "pending")
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.account_pending", "Cannot create listings while account is pending approval.", ErrorCategory.Validation));
        }

        if (InventoryQuantityRules.IsOutOfRange(request.AvailableQuantity))
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.quantity_out_of_range", InventoryQuantityRules.RangeMessage, ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.product_not_found", "Product not found.", ErrorCategory.NotFound));
        }

        VendorProductListing entity;
        if (!string.IsNullOrWhiteSpace(request.ListingId))
        {
            if (!Guid.TryParse(request.ListingId, out var listingId))
            {
                return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.invalid_id", "Listing id must be a valid UUID.", ErrorCategory.Validation));
            }

            entity = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken)
                ?? new VendorProductListing { VendorId = vendorId, ProductId = productId };
        }
        else
        {
            var existing = await repository.GetVendorProductListingByVendorProductAsync(vendorId, productId, cancellationToken);
            if (existing is not null && !existing.IsDeleted)
            {
                return Result.Failure<VendorProductListingDto>(new Error(
                    "vendors.listing.duplicate",
                    "You already have an active listing for this product.",
                    ErrorCategory.Validation));
            }

            entity = existing ?? new VendorProductListing { VendorId = vendorId, ProductId = productId };

            if (entity.IsDeleted)
            {
                entity.IsDeleted = false;
                entity.DeletedAt = null;
                entity.DeletedBy = null;
            }
        }

        var wasOutOfStock = entity.Id != Guid.Empty && entity.AvailableQuantity <= 0;
        var isNowAvailable = request.AvailableQuantity > 0;
        var isCreate = entity.Id == Guid.Empty;

        // Customers must see the Admin catalog name — ignore vendor-custom listing titles.
        var catalogTitle = !string.IsNullOrWhiteSpace(product.ProductName)
            ? product.ProductName.Trim()
            : (!string.IsNullOrWhiteSpace(request.ListingTitle) ? request.ListingTitle.Trim() : "Listing");
        entity.ListingTitle = catalogTitle;
        entity.DailyRent = product.DailyRent;
        entity.WeeklyRent = product.WeeklyRent;
        entity.MonthlyRent = product.MonthlyRent;
        entity.SecurityDeposit = product.SecurityDeposit;
        entity.AvailableQuantity = request.AvailableQuantity;
        var normalizedListingStatus = request.ListingStatus.Trim().ToLowerInvariant();
        if (normalizedListingStatus == "active")
        {
            normalizedListingStatus = "approved";
        }
        entity.ListingStatus = normalizedListingStatus;
        entity.ProductId = productId;

        if (entity.Id == Guid.Empty)
        {
            await repository.AddVendorProductListingAsync(entity, cancellationToken);
        }
        else
        {
            await repository.UpdateVendorProductListingAsync(entity, cancellationToken);
        }

        if (wasOutOfStock && isNowAvailable && entity.Id != Guid.Empty)
        {
            var customerIds = await customerRepository.GetCustomersByFavoriteListingAsync(entity.Id, cancellationToken);
            foreach (var cid in customerIds)
            {
                var notification = new Prilixor.VendorPortal.Domain.Customers.CustomerNotification
                {
                    CustomerId = cid,
                    NotificationType = "back_in_stock",
                    Title = "A favorite item is back in stock!",
                    Body = $"Good news! {entity.ListingTitle} from your favorites is now available to rent."
                };
                await customerRepository.AddCustomerNotificationAsync(notification, cancellationToken);
            }
            if (customerIds.Any())
            {
                await customerRepository.SaveChangesAsync(cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);

        // Notify Admins so they can set / review catalog pricing for the listing's product.
        var chemicalIds = await repository.GetChemicalProductIdsAsync(new List<Guid> { productId }, cancellationToken);
        var listingKind = chemicalIds.Contains(productId) ? "chemical" : "product";
        var admins = await repository.GetAdminUsersAsync(cancellationToken);
        var systemAdmin = admins.FirstOrDefault(a => a.IsActive) ?? admins.FirstOrDefault();
        if (systemAdmin is not null)
        {
            var action = isCreate ? "vendor.listing.created" : "vendor.listing.updated";
            var verb = isCreate ? "created" : "updated";
            await repository.AddAdminAuditLogAsync(new AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminId = systemAdmin.Id,
                ActionType = action,
                EntityType = "vendor_product_listing",
                EntityId = entity.Id,
                NewValue = $"{{\"kind\":\"{listingKind}\",\"status\":\"{verb}\",\"productId\":\"{productId}\",\"vendorId\":\"{vendorId}\"}}",
                Notes = $"{vendor.Email} {verb} {listingKind} listing \"{entity.ListingTitle}\". Open this vendor's product to set a price if it should differ from the catalog."
            }, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }
        
        var favoriteCounts = await customerRepository.GetFavoriteCountsByProductsAsync(cancellationToken);

        return Result.Success(new VendorProductListingDto(
            entity.Id.ToString(),
            entity.VendorId.ToString(),
            entity.ProductId.ToString(),
            entity.ListingTitle,
            entity.DailyRent,
            entity.WeeklyRent,
            entity.MonthlyRent,
            entity.SecurityDeposit,
            entity.AvailableQuantity,
            entity.ListingStatus,
            favoriteCounts.GetValueOrDefault(entity.ProductId, 0)));
    }
}

public sealed record DeleteVendorProductListingCommand(string VendorId, string ListingId) : ICommand;

public sealed class DeleteVendorProductListingCommandValidator : AbstractValidator<DeleteVendorProductListingCommand>
{
    public DeleteVendorProductListingCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
    }
}

internal sealed class DeleteVendorProductListingCommandHandler(
    IVendorOnboardingRepository repository,
    ICustomerRepository customerRepository)
    : ICommandHandler<DeleteVendorProductListingCommand>
{
    public async Task<Result> Handle(DeleteVendorProductListingCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId)
            || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure(new Error("vendors.listing.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        // Check if there are active customer rental orders for this listing
        if (await customerRepository.HasActiveOrdersForListingAsync(listingId, cancellationToken))
        {
            return Result.Failure(new Error(
                "vendors.listing.active_orders",
                "Cannot delete listing because there are active or pending customer rental orders associated with it. Please complete or cancel those orders first.",
                ErrorCategory.Validation));
        }

        await repository.DeleteVendorProductListingAsync(vendorId, listingId, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record GetVendorProductListingsQuery(string VendorId) : IQuery<List<VendorProductListingDto>>;

internal sealed class GetVendorProductListingsQueryHandler(
    IVendorOnboardingRepository repository,
    ICustomerRepository customerRepository,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetVendorProductListingsQuery, List<VendorProductListingDto>>
{
    public async Task<Result<List<VendorProductListingDto>>> Handle(GetVendorProductListingsQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<List<VendorProductListingDto>>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        var rows = await repository.GetVendorProductListingsAsync(vendorId, cancellationToken);
        
        var listingIds = rows.Select(x => x.Id).ToList();
        var favoriteCounts = new Dictionary<Guid, int>();
        if (listingIds.Any())
        {
            favoriteCounts = await customerRepository.GetFavoriteCountsByProductsAsync(cancellationToken);
        }

        // Determine which products belong to chemical categories
        var chemicalProductIds = await repository.GetChemicalProductIdsAsync(
            rows.Select(x => x.ProductId).Distinct().ToList(), cancellationToken);

        var listingImages = await repository.GetVendorProductImagesByListingIdsAsync(listingIds, cancellationToken);
        var listingImagesByListingId = listingImages
            .GroupBy(x => x.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var productIds = rows.Select(x => x.ProductId).Distinct().ToList();
        var productImages = await repository.GetProductImagesByProductIdsAsync(productIds, cancellationToken);
        var productImagesByProductId = productImages
            .GroupBy(x => x.ProductId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var result = rows.Select(x =>
        {
            var (primaryImageUrl, primaryThumbnailUrl) = ResolvePrimaryImageUrls(
                listingImagesByListingId.GetValueOrDefault(x.Id),
                productImagesByProductId.GetValueOrDefault(x.ProductId),
                fileUrlResolver);

            return new VendorProductListingDto(
                x.Id.ToString(),
                x.VendorId.ToString(),
                x.ProductId.ToString(),
                x.ListingTitle,
                x.DailyRent,
                x.WeeklyRent,
                x.MonthlyRent,
                x.SecurityDeposit,
                x.AvailableQuantity,
                x.ListingStatus,
                favoriteCounts.GetValueOrDefault(x.ProductId, 0),
                chemicalProductIds.Contains(x.ProductId),
                primaryImageUrl,
                primaryThumbnailUrl);
        }).ToList();

        return Result.Success(result);
    }

    private static (string? PrimaryImageUrl, string? PrimaryThumbnailUrl) ResolvePrimaryImageUrls(
        List<VendorProductImage>? listingImages,
        List<ProductImage>? productImages,
        IVendorFileUrlResolver fileUrlResolver)
    {
        var listingPrimary = PickPrimaryListingImage(listingImages);
        if (listingPrimary is not null)
        {
            return (
                fileUrlResolver.Resolve(listingPrimary.ImageUrl),
                string.IsNullOrWhiteSpace(listingPrimary.ThumbnailUrl)
                    ? null
                    : fileUrlResolver.Resolve(listingPrimary.ThumbnailUrl));
        }

        var productPrimary = PickPrimaryProductImage(productImages);
        if (productPrimary is null)
            return (null, null);

        return (
            fileUrlResolver.Resolve(productPrimary.ImageUrl),
            string.IsNullOrWhiteSpace(productPrimary.ThumbnailUrl)
                ? null
                : fileUrlResolver.Resolve(productPrimary.ThumbnailUrl));
    }

    private static VendorProductImage? PickPrimaryListingImage(List<VendorProductImage>? images) =>
        images?
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder)
            .FirstOrDefault();

    private static ProductImage? PickPrimaryProductImage(List<ProductImage>? images) =>
        images?
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder)
            .FirstOrDefault();
}

public sealed record AddVendorProductImageCommand(
    string VendorId,
    string ListingId,
    string ImageUrl,
    int DisplayOrder,
    bool IsPrimary,
    string? ThumbnailUrl = null) : ICommand<VendorProductImageDto>;

public sealed class AddVendorProductImageCommandValidator : AbstractValidator<AddVendorProductImageCommand>
{
    public AddVendorProductImageCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.ImageUrl).NotEmpty();
        RuleFor(x => x.DisplayOrder).GreaterThan(0);
    }
}

internal sealed class AddVendorProductImageCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : ICommandHandler<AddVendorProductImageCommand, VendorProductImageDto>
{
    public async Task<Result<VendorProductImageDto>> Handle(AddVendorProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorProductImageDto>(new Error("vendors.listing.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorProductImageDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        if (request.IsPrimary)
        {
            var existingImages = await repository.GetVendorProductImagesAsync(listingId, cancellationToken);
            var hadPrimary = existingImages.Any(i => i.IsPrimary);
            foreach (var img in existingImages.Where(i => i.IsPrimary))
            {
                img.IsPrimary = false;
                await repository.UpdateVendorProductImageAsync(img, cancellationToken);
            }

            if (hadPrimary)
            {
                await repository.SaveChangesAsync(cancellationToken);
            }
        }

        var entity = new VendorProductImage
        {
            VendorProductListingId = listingId,
            ImageUrl = request.ImageUrl,
            ThumbnailUrl = string.IsNullOrWhiteSpace(request.ThumbnailUrl) ? null : request.ThumbnailUrl.Trim(),
            DisplayOrder = request.DisplayOrder,
            IsPrimary = request.IsPrimary
        };

        await repository.AddVendorProductImageAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorProductImageDto(
            entity.Id.ToString(),
            entity.VendorProductListingId.ToString(),
            fileUrlResolver.Resolve(entity.ImageUrl),
            entity.DisplayOrder,
            entity.IsPrimary,
            string.IsNullOrWhiteSpace(entity.ThumbnailUrl) ? null : fileUrlResolver.Resolve(entity.ThumbnailUrl)));
    }
}

public sealed record GetVendorProductImagesQuery(string VendorId, string ListingId) : IQuery<List<VendorProductImageDto>>;

internal sealed class GetVendorProductImagesQueryHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetVendorProductImagesQuery, List<VendorProductImageDto>>
{
    public async Task<Result<List<VendorProductImageDto>>> Handle(GetVendorProductImagesQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<List<VendorProductImageDto>>(new Error("vendors.listing.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<List<VendorProductImageDto>>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var rows = await repository.GetVendorProductImagesAsync(listingId, cancellationToken);
        var result = rows.Select(x => new VendorProductImageDto(
            x.Id.ToString(),
            x.VendorProductListingId.ToString(),
            fileUrlResolver.Resolve(x.ImageUrl),
            x.DisplayOrder,
            x.IsPrimary,
            string.IsNullOrWhiteSpace(x.ThumbnailUrl) ? null : fileUrlResolver.Resolve(x.ThumbnailUrl))).ToList();

        return Result.Success(result);
    }
}

public sealed record DeleteVendorProductImageCommand(string VendorId, string ListingId, string ImageId) : ICommand;

public sealed class DeleteVendorProductImageCommandValidator : AbstractValidator<DeleteVendorProductImageCommand>
{
    public DeleteVendorProductImageCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.ImageId).NotEmpty();
    }
}

internal sealed class DeleteVendorProductImageCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<DeleteVendorProductImageCommand>
{
    public async Task<Result> Handle(DeleteVendorProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId)
            || !Guid.TryParse(request.ListingId, out var listingId)
            || !Guid.TryParse(request.ImageId, out var imageId))
        {
            return Result.Failure(new Error("vendors.listing.invalid_id", "Vendor/listing/image id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var image = await repository.GetVendorProductImageByIdAsync(vendorId, listingId, imageId, cancellationToken);
        if (image is null)
        {
            return Result.Failure(new Error("vendors.listing.image.not_found", "Listing image not found.", ErrorCategory.NotFound));
        }

        await uploadStorage.DeleteStoredFileAsync(image.ImageUrl, cancellationToken);
        if (!string.IsNullOrWhiteSpace(image.ThumbnailUrl))
            await uploadStorage.DeleteStoredFileAsync(image.ThumbnailUrl, cancellationToken);

        var wasPrimary = image.IsPrimary;
        image.IsDeleted = true;
        image.DeletedAt = DateTimeOffset.UtcNow;
        image.DeletedBy = vendorId;
        image.IsPrimary = false;
        await repository.UpdateVendorProductImageAsync(image, cancellationToken);

        if (wasPrimary)
        {
            await repository.SaveChangesAsync(cancellationToken);

            var remaining = await repository.GetVendorProductImagesAsync(listingId, cancellationToken);
            var fallback = remaining
                .Where(x => x.Id != imageId)
                .OrderBy(x => x.DisplayOrder)
                .FirstOrDefault();

            if (fallback is not null && !fallback.IsPrimary)
            {
                fallback.IsPrimary = true;
                await repository.UpdateVendorProductImageAsync(fallback, cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetPrimaryProductImageCommand(string ProductId, string ImageId) : ICommand;

public sealed class SetPrimaryProductImageCommandValidator : AbstractValidator<SetPrimaryProductImageCommand>
{
    public SetPrimaryProductImageCommandValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.ImageId).NotEmpty();
    }
}

internal sealed class SetPrimaryProductImageCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<SetPrimaryProductImageCommand>
{
    public async Task<Result> Handle(SetPrimaryProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.ProductId, out var productId)
            || !Guid.TryParse(request.ImageId, out var imageId))
        {
            return Result.Failure(new Error("products.image.invalid_id", "Product/image id must be a valid UUID.", ErrorCategory.Validation));
        }

        var product = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure(new Error("products.not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var image = await repository.GetProductImageByIdAsync(productId, imageId, cancellationToken);
        if (image is null)
        {
            return Result.Failure(new Error("products.image.not_found", "Product image not found.", ErrorCategory.NotFound));
        }

        var existing = await repository.GetProductImagesAsync(productId, cancellationToken);
        var needsClear = existing.Any(x => x.IsPrimary && x.Id != imageId);
        foreach (var row in existing.Where(x => x.IsPrimary && x.Id != imageId))
        {
            row.IsPrimary = false;
            await repository.UpdateProductImageAsync(row, cancellationToken);
        }

        if (needsClear)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        if (!image.IsPrimary)
        {
            image.IsPrimary = true;
            await repository.UpdateProductImageAsync(image, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

public sealed record AddVendorProductDocumentCommand(
    string VendorId,
    string ListingId,
    string DocumentType,
    string FileUrl) : ICommand<VendorProductDocumentDto>;

public sealed class AddVendorProductDocumentCommandValidator : AbstractValidator<AddVendorProductDocumentCommand>
{
    public AddVendorProductDocumentCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.DocumentType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.FileUrl).NotEmpty();
    }
}

internal sealed class AddVendorProductDocumentCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : ICommandHandler<AddVendorProductDocumentCommand, VendorProductDocumentDto>
{
    public async Task<Result<VendorProductDocumentDto>> Handle(AddVendorProductDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorProductDocumentDto>(new Error("vendors.listing.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorProductDocumentDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var entity = new VendorProductDocument
        {
            VendorProductListingId = listingId,
            DocumentType = request.DocumentType,
            FileUrl = request.FileUrl,
            VerificationStatus = "pending"
        };

        await repository.AddVendorProductDocumentAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorProductDocumentDto(
            entity.Id.ToString(),
            entity.VendorProductListingId.ToString(),
            entity.DocumentType,
            fileUrlResolver.Resolve(entity.FileUrl),
            entity.VerificationStatus,
            entity.RejectionReason,
            entity.VerifiedAt));
    }
}

public sealed record GetVendorProductDocumentsQuery(string VendorId, string ListingId) : IQuery<List<VendorProductDocumentDto>>;

internal sealed class GetVendorProductDocumentsQueryHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetVendorProductDocumentsQuery, List<VendorProductDocumentDto>>
{
    public async Task<Result<List<VendorProductDocumentDto>>> Handle(GetVendorProductDocumentsQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId) || !Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<List<VendorProductDocumentDto>>(new Error("vendors.listing.invalid_id", "Vendor/listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<List<VendorProductDocumentDto>>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var rows = await repository.GetVendorProductDocumentsAsync(listingId, cancellationToken);
        var result = rows.Select(x => new VendorProductDocumentDto(
            x.Id.ToString(),
            x.VendorProductListingId.ToString(),
            x.DocumentType,
            fileUrlResolver.Resolve(x.FileUrl),
            x.VerificationStatus,
            x.RejectionReason,
            x.VerifiedAt)).ToList();

        return Result.Success(result);
    }
}

public sealed record DeleteVendorProductDocumentCommand(string VendorId, string ListingId, string DocumentId) : ICommand;

public sealed class DeleteVendorProductDocumentCommandValidator : AbstractValidator<DeleteVendorProductDocumentCommand>
{
    public DeleteVendorProductDocumentCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.DocumentId).NotEmpty();
    }
}

internal sealed class DeleteVendorProductDocumentCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<DeleteVendorProductDocumentCommand>
{
    public async Task<Result> Handle(DeleteVendorProductDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId)
            || !Guid.TryParse(request.ListingId, out var listingId)
            || !Guid.TryParse(request.DocumentId, out var documentId))
        {
            return Result.Failure(new Error("vendors.listing.invalid_id", "Vendor/listing/document id must be a valid UUID.", ErrorCategory.Validation));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var document = await repository.GetVendorProductDocumentByIdAsync(vendorId, listingId, documentId, cancellationToken);
        if (document is null)
        {
            return Result.Failure(new Error("vendors.listing.document.not_found", "Listing document not found.", ErrorCategory.NotFound));
        }

        await uploadStorage.DeleteStoredFileAsync(document.FileUrl, cancellationToken);

        document.IsDeleted = true;
        document.DeletedAt = DateTimeOffset.UtcNow;
        document.DeletedBy = vendorId;
        await repository.UpdateVendorProductDocumentAsync(document, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record UpdateProductCategoryCommand(
    string Id,
    string CategoryName,
    bool PrescriptionRequired,
    bool DepositRequired,
    bool InstallationRequired,
    bool IsChemical,
    bool IsActive,
    bool EmergencySupportEnabled = false) : ICommand<ProductCategoryDto>;

public sealed class UpdateProductCategoryCommandValidator : AbstractValidator<UpdateProductCategoryCommand>
{
    public UpdateProductCategoryCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.CategoryName).NotEmpty().MaximumLength(150);
    }
}

internal sealed class UpdateProductCategoryCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<UpdateProductCategoryCommand, ProductCategoryDto>
{
    public async Task<Result<ProductCategoryDto>> Handle(UpdateProductCategoryCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.Id, out var categoryId))
        {
            return Result.Failure<ProductCategoryDto>(new Error("products.invalid_category_id", "Category id must be a valid UUID.", ErrorCategory.Validation));
        }

        var entity = await repository.GetProductCategoryByIdAsync(categoryId, cancellationToken);
        if (entity is null)
        {
            return Result.Failure<ProductCategoryDto>(new Error("products.category_not_found", "Product category not found.", ErrorCategory.NotFound));
        }

        entity.CategoryName = request.CategoryName;
        entity.PrescriptionRequired = request.PrescriptionRequired;
        entity.DepositRequired = request.DepositRequired;
        entity.InstallationRequired = request.InstallationRequired;
        entity.IsChemical = request.IsChemical;
        entity.IsActive = request.IsActive;
        entity.EmergencySupportEnabled = request.EmergencySupportEnabled;

        await repository.UpdateProductCategoryAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new ProductCategoryDto(
            entity.Id.ToString(),
            entity.CategoryName,
            entity.PrescriptionRequired,
            entity.DepositRequired,
            entity.InstallationRequired,
            entity.IsChemical,
            entity.IsActive,
            entity.EmergencySupportEnabled));
    }
}

public sealed record DeleteProductCategoryCommand(string Id) : ICommand;

public sealed class DeleteProductCategoryCommandValidator : AbstractValidator<DeleteProductCategoryCommand>
{
    public DeleteProductCategoryCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

internal sealed class DeleteProductCategoryCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<DeleteProductCategoryCommand>
{
    public async Task<Result> Handle(DeleteProductCategoryCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.Id, out var categoryId))
        {
            return Result.Failure(new Error("products.invalid_category_id", "Category id must be a valid UUID.", ErrorCategory.Validation));
        }

        var entity = await repository.GetProductCategoryByIdAsync(categoryId, cancellationToken);
        if (entity is null)
        {
            return Result.Failure(new Error("products.category_not_found", "Product category not found.", ErrorCategory.NotFound));
        }

        // Check if category has products
        var products = await repository.GetProductsAsync(categoryId, cancellationToken);
        if (products.Any())
        {
            return Result.Failure(new Error("products.category_has_products", "Cannot delete category with existing products.", ErrorCategory.Validation));
        }

        await repository.DeleteProductCategoryAsync(categoryId, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

public sealed record UpdateProductCommand(
    string Id,
    string CategoryId,
    string ProductName,
    string? BrandName,
    string? ModelName,
    string? ShortDescription,
    string? LongDescription,
    decimal DailyRent,
    decimal WeeklyRent,
    decimal MonthlyRent,
    decimal SecurityDeposit,
    decimal? BuyPrice,
    decimal VendorDailyRent,
    decimal VendorWeeklyRent,
    decimal VendorMonthlyRent,
    decimal VendorSecurityDeposit,
    decimal? VendorBuyPrice,
    decimal GstPercent,
    bool IsRentEnabled,
    bool IsBuyEnabled,
    bool IsActive,
    List<CreateOrUpdateProductVariantDto>? Variants = null,
    List<CreateOrUpdateProductRentalPricingPlanDto>? RentalPricingPlans = null,
    string? CasNumber = null,
    string? ChemicalFormula = null,
    decimal? PurityPercentage = null,
    decimal? MolecularWeight = null,
    string? BaseUnit = null,
    string? SdsDocumentUrl = null,
    string? CoaDocumentUrl = null,
    int? MinimumRentalDays = null,
    bool? EmergencySupport = null) : ICommand<ProductDto>;

public sealed class UpdateProductCommandValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.DailyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.WeeklyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MonthlyRent).GreaterThanOrEqualTo(0);
        RuleFor(x => x.SecurityDeposit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BuyPrice).GreaterThanOrEqualTo(0).When(x => x.BuyPrice.HasValue);
        RuleFor(x => x.GstPercent).GreaterThanOrEqualTo(0).LessThanOrEqualTo(100);
        RuleFor(x => x.DailyRent)
            .GreaterThan(0)
            .When(x => x.IsRentEnabled)
            .WithErrorCode(RentalPricingEngine.DailyRateRequiredCode)
            .WithMessage(RentalPricingEngine.DailyRateRequiredMessage);
        RuleFor(x => x.MinimumRentalDays)
            .InclusiveBetween(1, 3650)
            .When(x => x.MinimumRentalDays.HasValue);
    }
}

internal sealed class UpdateProductCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver,
    IRentalPricingService rentalPricingService)
    : ICommandHandler<UpdateProductCommand, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.Id, out var productId))
        {
            return Result.Failure<ProductDto>(new Error("products.invalid_product_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.CategoryId, out var categoryId))
        {
            return Result.Failure<ProductDto>(new Error("products.invalid_category_id", "Category id must be a valid UUID.", ErrorCategory.Validation));
        }

        var entity = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (entity is null)
        {
            return Result.Failure<ProductDto>(new Error("products.product_not_found", "Product not found.", ErrorCategory.NotFound));
        }

        var category = await repository.GetProductCategoryByIdAsync(categoryId, cancellationToken);
        if (category is null)
        {
            return Result.Failure<ProductDto>(new Error("products.category_not_found", "Product category not found.", ErrorCategory.NotFound));
        }

        entity.CategoryId = categoryId;
        entity.ProductName = request.ProductName;
        entity.BrandName = request.BrandName;
        entity.ModelName = request.ModelName;
        entity.ShortDescription = request.ShortDescription;
        entity.LongDescription = request.LongDescription;
        entity.DailyRent = request.DailyRent;
        entity.WeeklyRent = request.WeeklyRent;
        entity.MonthlyRent = request.MonthlyRent;
        entity.SecurityDeposit = request.SecurityDeposit;
        entity.BuyPrice = request.BuyPrice;
        entity.VendorDailyRent = request.VendorDailyRent;
        entity.VendorWeeklyRent = request.VendorWeeklyRent;
        entity.VendorMonthlyRent = request.VendorMonthlyRent;
        entity.VendorSecurityDeposit = request.VendorSecurityDeposit;
        entity.VendorBuyPrice = request.VendorBuyPrice;
        entity.GstPercent = request.GstPercent;
        entity.IsRentEnabled = request.IsRentEnabled;
        entity.IsBuyEnabled = request.IsBuyEnabled;
        entity.IsActive = request.IsActive;
        entity.MinimumRentalDays = RentalPricingEngine.NormalizeMinimumRentalDays(request.MinimumRentalDays);
        entity.EmergencySupport = request.EmergencySupport;

        if (request.Variants != null)
        {
            entity.Variants ??= new List<ProductVariant>();
            foreach (var v in request.Variants)
            {
                var existing = FindMatchingVariant(entity.Variants, v);
                if (existing is null)
                {
                    entity.Variants.Add(new ProductVariant
                    {
                        Id = Guid.CreateVersion7(),
                        ProductId = entity.Id,
                        Sku = v.Sku,
                        SizeValue = v.SizeValue,
                        SizeUnit = v.SizeUnit,
                        VendorPrice = v.VendorPrice,
                        BuyPrice = v.BuyPrice,
                        IsActive = v.IsActive
                    });
                }
                else
                {
                    existing.Sku = v.Sku;
                    existing.SizeValue = v.SizeValue;
                    existing.SizeUnit = v.SizeUnit;
                    existing.VendorPrice = v.VendorPrice;
                    existing.BuyPrice = v.BuyPrice;
                    existing.IsActive = v.IsActive;
                }
            }
            var toRemove = entity.Variants
                .Where(x => request.Variants.All(v => !VariantMatches(x, v)))
                .ToList();
            foreach (var tr in toRemove)
            {
                entity.Variants.Remove(tr);
            }
        }

        if (request.RentalPricingPlans != null)
        {
            ProductRentalPricingPlanSync.Apply(entity, request.RentalPricingPlans);
        }

        if (entity.IsRentEnabled)
        {
            var durationMasters = await repository.GetRentalDurationMastersAsync(activeOnly: true, cancellationToken);
            var pricing = rentalPricingService.ApplyAutomaticPricing(entity, durationMasters);
            if (pricing.IsFailure)
            {
                return Result.Failure<ProductDto>(pricing.Errors);
            }
        }

        var hasChemicalFields = !string.IsNullOrWhiteSpace(request.CasNumber)
            || !string.IsNullOrWhiteSpace(request.ChemicalFormula)
            || !string.IsNullOrWhiteSpace(request.BaseUnit)
            || request.PurityPercentage.HasValue
            || request.MolecularWeight.HasValue
            || !string.IsNullOrWhiteSpace(request.SdsDocumentUrl)
            || !string.IsNullOrWhiteSpace(request.CoaDocumentUrl);

        // Only apply chemical field updates when the request carries chemical data.
        // Partial updates (e.g. status toggle) must not wipe CAS/formula/base unit to null.
        if (hasChemicalFields)
        {
            entity.ChemicalProperty ??= new ChemicalProperty
            {
                Id = Guid.CreateVersion7(),
                ProductId = entity.Id
            };
            entity.ChemicalProperty.CasNumber = string.IsNullOrWhiteSpace(request.CasNumber) ? null : request.CasNumber.Trim();
            entity.ChemicalProperty.ChemicalFormula = string.IsNullOrWhiteSpace(request.ChemicalFormula) ? null : request.ChemicalFormula.Trim();
            entity.ChemicalProperty.PurityPercentage = request.PurityPercentage;
            entity.ChemicalProperty.MolecularWeight = request.MolecularWeight;
            entity.ChemicalProperty.BaseUnit = string.IsNullOrWhiteSpace(request.BaseUnit) ? "Kg" : request.BaseUnit.Trim();
            entity.ChemicalProperty.SdsDocumentUrl = string.IsNullOrWhiteSpace(request.SdsDocumentUrl) ? null : request.SdsDocumentUrl.Trim();
            entity.ChemicalProperty.CoaDocumentUrl = string.IsNullOrWhiteSpace(request.CoaDocumentUrl) ? null : request.CoaDocumentUrl.Trim();
        }
        else if (category.IsChemical && entity.ChemicalProperty is null)
        {
            entity.ChemicalProperty = new ChemicalProperty
            {
                Id = Guid.CreateVersion7(),
                ProductId = entity.Id,
                BaseUnit = "Kg"
            };
        }

        await repository.UpdateProductAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        var liveIcons = RentalDurationIconLiveResolve.ToLookup(
            await repository.GetRentalDurationIconsAsync(activeOnly: false, cancellationToken));

        return Result.Success(new ProductDto(
            entity.Id.ToString(),
            entity.CategoryId.ToString(),
            entity.ProductName,
            entity.BrandName,
            entity.ModelName,
            entity.ShortDescription,
            entity.LongDescription,
            entity.DailyRent,
            entity.WeeklyRent,
            entity.MonthlyRent,
            entity.SecurityDeposit,
            entity.BuyPrice,
            entity.VendorDailyRent,
            entity.VendorWeeklyRent,
            entity.VendorMonthlyRent,
            entity.VendorSecurityDeposit,
            entity.VendorBuyPrice,
            entity.GstPercent,
            entity.IsRentEnabled,
            entity.IsBuyEnabled,
            entity.IsActive,
            [],
            entity.Variants?.Select(v => new ProductVariantDto(
                v.Id.ToString(),
                v.ProductId.ToString(),
                v.Sku,
                v.SizeValue,
                v.SizeUnit,
                v.VendorPrice,
                v.BuyPrice,
                v.IsActive)).ToList() ?? [],
            entity.ChemicalProperty?.CasNumber,
            entity.ChemicalProperty?.ChemicalFormula,
            entity.ChemicalProperty?.PurityPercentage,
            entity.ChemicalProperty?.MolecularWeight,
            entity.ChemicalProperty?.BaseUnit,
            entity.ChemicalProperty?.SdsDocumentUrl,
            entity.ChemicalProperty?.CoaDocumentUrl,
            0,
            ProductRentalPricingPlanSync.ToDtos(entity.RentalPricingPlans, fileUrlResolver, liveIcons),
            ProductCatalogDocuments.ToDtos(entity, fileUrlResolver),
            entity.MinimumRentalDays,
            entity.EmergencySupport));
    }

    private static ProductVariant? FindMatchingVariant(
        IEnumerable<ProductVariant> variants,
        CreateOrUpdateProductVariantDto dto) =>
        variants.FirstOrDefault(x => VariantMatches(x, dto));

    private static bool VariantMatches(ProductVariant variant, CreateOrUpdateProductVariantDto dto)
    {
        if (!string.IsNullOrWhiteSpace(dto.Id) && Guid.TryParse(dto.Id, out var variantId) && variant.Id == variantId)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(dto.Sku)
            && string.Equals(variant.Sku, dto.Sku, StringComparison.OrdinalIgnoreCase);
    }
}

public static class ProductRentalPricingPlanSync
{
    public static List<ProductRentalPricingPlanDto> ToDtos(
        IEnumerable<ProductRentalPricingPlan>? plans,
        IVendorFileUrlResolver? fileUrlResolver = null,
        IReadOnlyDictionary<Guid, RentalDurationIcon>? liveIcons = null) =>
        plans?
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.DurationDays)
            .Select(p =>
            {
                var icon = RentalDurationIconLiveResolve.Resolve(p, liveIcons, fileUrlResolver);
                var discountType = RentalPricingPlanMath.NormalizeDiscountType(p.DiscountType);
                var isAutomatic = !RentalPricingPlanMath.IsManualOverride(discountType);
                var discountAmount = Math.Max(0m, decimal.Round(p.NormalPrice - p.FinalRentalPrice, 2, MidpointRounding.AwayFromZero));
                return new ProductRentalPricingPlanDto(
                    p.Id.ToString(),
                    p.ProductId.ToString(),
                    p.DurationLabel,
                    p.DurationDays,
                    p.NormalPrice,
                    discountType,
                    p.DiscountValue,
                    p.FinalRentalPrice,
                    p.IsRecommended,
                    p.IsActive,
                    p.SortOrder,
                    p.RentalDurationMasterId?.ToString(),
                    p.BillingCycles,
                    p.RentalDurationIconId?.ToString(),
                    icon.IconUrl,
                    icon.IconThumbnailUrl,
                    icon.ValueTier,
                    icon.IconName,
                    discountAmount,
                    isAutomatic);
            })
            .ToList()
        ?? [];

    public static List<ProductRentalPricingPlanDto> ToProjectedDtos(
        Product product,
        IReadOnlyList<RentalDurationMaster> masters,
        Domain.Options.RentalPricingOptions? options,
        IVendorFileUrlResolver? fileUrlResolver = null,
        IReadOnlyDictionary<Guid, RentalDurationIcon>? liveIcons = null)
    {
        if (product.IsRentEnabled && product.DailyRent > 0m)
        {
            var calculation = RentalPricingEngine.Calculate(
                product.DailyRent,
                product.BuyPrice,
                ProductRentalPricingApplicator.ToDurationInputs(masters),
                ProductRentalPricingApplicator.ToExistingInputs(product.RentalPricingPlans),
                options ?? new Domain.Options.RentalPricingOptions(),
                minimumRentalDays: product.MinimumRentalDays);
            return ToDtosFromCalculation(product.Id, calculation, product.RentalPricingPlans, fileUrlResolver, liveIcons);
        }

        return ToDtos(product.RentalPricingPlans, fileUrlResolver, liveIcons);
    }

    public static List<ProductRentalPricingPlanDto> ToDtosFromCalculation(
        Guid productId,
        RentalPricingCalculation calculation,
        IEnumerable<ProductRentalPricingPlan>? existingPlans = null,
        IVendorFileUrlResolver? fileUrlResolver = null,
        IReadOnlyDictionary<Guid, RentalDurationIcon>? liveIcons = null)
    {
        var existingByMaster = (existingPlans ?? [])
            .Where(p => p.RentalDurationMasterId.HasValue)
            .GroupBy(p => p.RentalDurationMasterId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        return calculation.Plans
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.DurationDays)
            .Select(p =>
            {
                existingByMaster.TryGetValue(p.DurationMasterId, out var row);
                var icon = RentalDurationIconLiveResolve.Resolve(
                    row?.RentalDurationIconId ?? p.RentalDurationIconId,
                    row?.IconUrl ?? p.IconUrl,
                    row?.IconThumbnailUrl ?? p.IconThumbnailUrl,
                    row?.ValueTier ?? p.ValueTier,
                    row?.IconName ?? p.IconName,
                    liveIcons,
                    fileUrlResolver);
                var planId = p.ExistingPlanId ?? row?.Id ?? Guid.Empty;
                return new ProductRentalPricingPlanDto(
                    planId == Guid.Empty ? string.Empty : planId.ToString(),
                    productId.ToString(),
                    p.DurationLabel,
                    p.DurationDays,
                    p.BasePrice,
                    p.PersistDiscountType,
                    p.DiscountValue,
                    p.FinalPrice,
                    p.IsRecommended,
                    p.IsEligible,
                    p.SortOrder,
                    p.DurationMasterId.ToString(),
                    p.BillingCycles,
                    (row?.RentalDurationIconId ?? p.RentalDurationIconId)?.ToString(),
                    icon.IconUrl,
                    icon.IconThumbnailUrl,
                    icon.ValueTier,
                    icon.IconName,
                    p.DiscountAmount,
                    p.IsAutomatic);
            })
            .ToList();
    }

    /// <summary>
    /// Persist durable storage keys (S3 relative / uploads/…), never short-lived presigned URLs.
    /// </summary>
    private static string? PersistStoredFileRef(string? incoming, string? existing)
    {
        if (string.IsNullOrWhiteSpace(incoming))
            return null;

        var value = incoming.Trim();
        if (LooksLikePresignedS3Url(value) && !string.IsNullOrWhiteSpace(existing))
            return existing.Trim();

        return value;
    }

    private static bool LooksLikePresignedS3Url(string value) =>
        value.Contains(".amazonaws.com/", StringComparison.OrdinalIgnoreCase)
        || value.Contains("X-Amz-", StringComparison.OrdinalIgnoreCase);

    public static void Apply(Product entity, IReadOnlyList<CreateOrUpdateProductRentalPricingPlanDto> plans)
    {
        entity.RentalPricingPlans ??= new List<ProductRentalPricingPlan>();
        var keepIds = new HashSet<Guid>();
        ProductRentalPricingPlan? lastRecommended = null;

        foreach (var dto in plans)
        {
            var discountType = dto.ResetToAutomatic
                ? RentalPricingPlanMath.None
                : RentalPricingPlanMath.NormalizeDiscountType(dto.DiscountType);
            var discountValue = dto.ResetToAutomatic ? 0m : dto.DiscountValue;
            var finalPrice = RentalPricingPlanMath.ComputeSafeFinalPrice(dto.NormalPrice, discountType, discountValue);
            var label = (dto.DurationLabel ?? string.Empty).Trim();
            Guid? masterId = null;
            if (!string.IsNullOrWhiteSpace(dto.RentalDurationMasterId)
                && Guid.TryParse(dto.RentalDurationMasterId, out var parsedMasterId))
            {
                masterId = parsedMasterId;
            }

            Guid? iconId = null;
            if (!string.IsNullOrWhiteSpace(dto.RentalDurationIconId)
                && Guid.TryParse(dto.RentalDurationIconId, out var parsedIconId))
            {
                iconId = parsedIconId;
            }

            ProductRentalPricingPlan? existing = null;
            if (!string.IsNullOrWhiteSpace(dto.Id) && Guid.TryParse(dto.Id, out var planId))
            {
                existing = entity.RentalPricingPlans.FirstOrDefault(x => x.Id == planId);
            }

            if (existing is null && masterId.HasValue)
            {
                existing = entity.RentalPricingPlans.FirstOrDefault(x => x.RentalDurationMasterId == masterId);
            }

            if (existing is null)
            {
                existing = new ProductRentalPricingPlan
                {
                    Id = !string.IsNullOrWhiteSpace(dto.Id) && Guid.TryParse(dto.Id, out var newId)
                        ? newId
                        : Guid.CreateVersion7(),
                    ProductId = entity.Id,
                };
                entity.RentalPricingPlans.Add(existing);
            }

            existing.DurationLabel = label;
            existing.DurationDays = Math.Max(1, dto.DurationDays);
            existing.BillingCycles = dto.BillingCycles > 0
                ? dto.BillingCycles
                : decimal.Round(existing.DurationDays / 28m, 2, MidpointRounding.AwayFromZero);
            existing.NormalPrice = Math.Max(0m, dto.NormalPrice);
            existing.DiscountType = discountType;
            existing.DiscountValue = Math.Max(0m, discountValue);
            existing.FinalRentalPrice = finalPrice;
            existing.IsRecommended = dto.IsRecommended;
            existing.IsActive = dto.IsActive;
            existing.SortOrder = dto.SortOrder;
            existing.RentalDurationMasterId = masterId;
            existing.RentalDurationIconId = iconId;
            existing.IconUrl = PersistStoredFileRef(dto.IconUrl, existing.IconUrl);
            existing.IconThumbnailUrl = PersistStoredFileRef(dto.IconThumbnailUrl, existing.IconThumbnailUrl);
            existing.ValueTier = string.IsNullOrWhiteSpace(dto.ValueTier)
                ? null
                : RentalDurationValueTiers.Normalize(dto.ValueTier, dto.IconName);
            existing.IconName = string.IsNullOrWhiteSpace(dto.IconName) ? null : dto.IconName.Trim();

            keepIds.Add(existing.Id);
            if (dto.IsRecommended)
            {
                lastRecommended = existing;
            }
        }

        foreach (var plan in entity.RentalPricingPlans)
        {
            plan.IsRecommended = lastRecommended is not null && plan.Id == lastRecommended.Id;
        }

        var toRemove = entity.RentalPricingPlans.Where(x => !keepIds.Contains(x.Id)).ToList();
        foreach (var tr in toRemove)
        {
            entity.RentalPricingPlans.Remove(tr);
        }
    }

    /// <summary>
    /// Builds / refreshes duration chart rows from active masters using the automatic pricing engine.
    /// Preserves manually configured percentage/fixed discounts.
    /// </summary>
    public static void SeedOrRefreshFromMasters(
        Product entity,
        IReadOnlyList<RentalDurationMaster> masters,
        decimal dailyRate)
    {
        if (masters.Count == 0 || dailyRate <= 0m)
        {
            return;
        }

        entity.DailyRent = dailyRate;
        var calculation = RentalPricingEngine.Calculate(
            dailyRate,
            entity.BuyPrice,
            ProductRentalPricingApplicator.ToDurationInputs(masters),
            ProductRentalPricingApplicator.ToExistingInputs(entity.RentalPricingPlans),
            minimumRentalDays: entity.MinimumRentalDays);
        ProductRentalPricingApplicator.Apply(entity, calculation);
    }
}

public sealed record DeleteProductCommand(string Id) : ICommand;

public sealed class DeleteProductCommandValidator : AbstractValidator<DeleteProductCommand>
{
    public DeleteProductCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

internal sealed class DeleteProductCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<DeleteProductCommand>
{
    public async Task<Result> Handle(DeleteProductCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.Id, out var productId))
        {
            return Result.Failure(new Error("products.invalid_product_id", "Product id must be a valid UUID.", ErrorCategory.Validation));
        }

        var entity = await repository.GetProductByIdAsync(productId, cancellationToken);
        if (entity is null)
        {
            return Result.Failure(new Error("products.product_not_found", "Product not found.", ErrorCategory.NotFound));
        }

        await repository.DeleteProductAsync(productId, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

public sealed record UploadCatalogExcelCommand(byte[] FileData, bool IsChemicalTemplate = false) : ICommand<ExcelUploadResponseDto>;

public sealed class UploadCatalogExcelCommandValidator : AbstractValidator<UploadCatalogExcelCommand>
{
    public UploadCatalogExcelCommandValidator()
    {
        RuleFor(x => x.FileData).NotEmpty().WithMessage("File data is required.");
    }
}

internal sealed class UploadCatalogExcelCommandHandler(
    IVendorOnboardingRepository repository,
    IRentalPricingService rentalPricingService)
    : ICommandHandler<UploadCatalogExcelCommand, ExcelUploadResponseDto>
{
    public async Task<Result<ExcelUploadResponseDto>> Handle(UploadCatalogExcelCommand request, CancellationToken cancellationToken)
    {
        var errors = new List<ExcelUploadErrorDto>();
        var categoriesCreated = 0;
        var productsCreated = 0;

        try
        {
            ExcelPackage.License.SetNonCommercialPersonal("Prilixor");
            using var stream = new MemoryStream(request.FileData);
            using var package = new ExcelPackage(stream);
            
            // Get all sheets
            var categoriesSheet = package.Workbook.Worksheets.FirstOrDefault(ws => ws.Name.Equals("Categories", StringComparison.OrdinalIgnoreCase));
            var productsSheet = package.Workbook.Worksheets.FirstOrDefault(ws => ws.Name.Equals(request.IsChemicalTemplate ? "Chemicals" : "Products", StringComparison.OrdinalIgnoreCase))
                                ?? package.Workbook.Worksheets.FirstOrDefault(ws => ws.Name.Equals("Products", StringComparison.OrdinalIgnoreCase));
            var variantsSheet = package.Workbook.Worksheets.FirstOrDefault(ws => ws.Name.Equals("Variants", StringComparison.OrdinalIgnoreCase));
            
            if (categoriesSheet == null && productsSheet == null)
            {
                var sheetName = request.IsChemicalTemplate ? "'Chemicals'" : "'Products'";
                return Result.Failure<ExcelUploadResponseDto>(new Error("excel.no_sheets", $"Excel file must contain 'Categories' and/or {sheetName} sheets.", ErrorCategory.Validation));
            }

            // Variants are chemical packaging sizes. Ignore them on equipment upload so a
            // leaked Variants sheet cannot attach Acetone/etc. sizes onto equipment products.
            var variantsLookup = new Dictionary<string, List<ProductVariant>>(StringComparer.OrdinalIgnoreCase);
            if (request.IsChemicalTemplate && variantsSheet != null)
            {
                var vRowCount = variantsSheet.Dimension?.Rows ?? 0;
                if (vRowCount > 1)
                {
                    for (int row = 2; row <= vRowCount; row++)
                    {
                        try
                        {
                            var productName = variantsSheet.Cells[row, 1].Text?.Trim();
                            var sku = variantsSheet.Cells[row, 2].Text?.Trim();
                            var sizeValueText = variantsSheet.Cells[row, 3].Text?.Trim();
                            var sizeUnit = variantsSheet.Cells[row, 4].Text?.Trim();
                            var vendorPriceText = variantsSheet.Cells[row, 5].Text?.Trim();
                            var buyPriceText = variantsSheet.Cells[row, 6].Text?.Trim();
                            var isActiveText = variantsSheet.Cells[row, 7].Text?.Trim();

                            if (string.IsNullOrEmpty(productName) || string.IsNullOrEmpty(sku))
                            {
                                continue;
                            }

                            if (!decimal.TryParse(sizeValueText, out var sizeValue)) sizeValue = 1m;
                            if (!decimal.TryParse(vendorPriceText, out var vendorPrice)) vendorPrice = 0m;
                            if (!decimal.TryParse(buyPriceText, out var buyPrice)) buyPrice = 0m;
                            bool isActive = string.IsNullOrEmpty(isActiveText) || isActiveText?.ToLower() == "true" || isActiveText?.ToLower() == "yes" || isActiveText == "1";

                            var variant = new ProductVariant
                            {
                                Id = Guid.NewGuid(),
                                Sku = sku,
                                SizeValue = sizeValue,
                                SizeUnit = string.IsNullOrEmpty(sizeUnit) ? "Kg" : sizeUnit,
                                VendorPrice = vendorPrice,
                                BuyPrice = buyPrice,
                                IsActive = isActive
                            };

                            if (!variantsLookup.TryGetValue(productName, out var list))
                            {
                                list = new List<ProductVariant>();
                                variantsLookup[productName] = list;
                            }
                            list.Add(variant);
                        }
                        catch (Exception ex)
                        {
                            errors.Add(new ExcelUploadErrorDto(row, "Variants", "row", $"Error processing row: {ex.Message}"));
                        }
                    }
                }
            }

            // Process Categories sheet
            if (categoriesSheet != null)
            {
                var rowCount = categoriesSheet.Dimension?.Rows ?? 0;
                if (rowCount > 1) // Skip header row
                {
                    for (int row = 2; row <= rowCount; row++)
                    {
                        try
                        {
                            var categoryName = categoriesSheet.Cells[row, 1].Text?.Trim();
                            var prescriptionRequiredText = categoriesSheet.Cells[row, 2].Text?.Trim();
                            var depositRequiredText = categoriesSheet.Cells[row, 3].Text?.Trim();
                            var installationRequiredText = categoriesSheet.Cells[row, 4].Text?.Trim();
                            var isActiveText = categoriesSheet.Cells[row, 5].Text?.Trim();

                            // Validate required fields
                            if (string.IsNullOrEmpty(categoryName))
                            {
                                errors.Add(new ExcelUploadErrorDto(row, "Categories", "category_name", "Category name is required."));
                                continue;
                            }

                            // Parse boolean fields
                            bool prescriptionRequired = prescriptionRequiredText?.ToLower() == "true" || prescriptionRequiredText?.ToLower() == "yes" || prescriptionRequiredText == "1";
                            bool depositRequired = depositRequiredText?.ToLower() == "true" || depositRequiredText?.ToLower() == "yes" || depositRequiredText == "1";
                            bool installationRequired = installationRequiredText?.ToLower() == "true" || installationRequiredText?.ToLower() == "yes" || installationRequiredText == "1";
                            bool isActive = string.IsNullOrEmpty(isActiveText) || isActiveText?.ToLower() == "true" || isActiveText?.ToLower() == "yes" || isActiveText == "1";

                            // Check if category already exists (including deleted ones)
                            var existingCategories = await repository.GetProductCategoriesAsync(cancellationToken, includeDeleted: true);
                            var existingCategory = existingCategories.FirstOrDefault(c => c.CategoryName.Equals(categoryName, StringComparison.OrdinalIgnoreCase));

                            if (existingCategory != null)
                            {
                                if (!existingCategory.IsDeleted)
                                {
                                    errors.Add(new ExcelUploadErrorDto(row, "Categories", "category_name", $"Category '{categoryName}' already exists."));
                                    continue;
                                }

                                // Restore deleted category
                                existingCategory.IsDeleted = false;
                                existingCategory.DeletedAt = null;
                                existingCategory.DeletedBy = null;
                                existingCategory.PrescriptionRequired = prescriptionRequired;
                                existingCategory.DepositRequired = depositRequired;
                                existingCategory.InstallationRequired = installationRequired;
                                existingCategory.IsChemical = request.IsChemicalTemplate;
                                existingCategory.IsActive = isActive;

                                await repository.UpdateProductCategoryAsync(existingCategory, cancellationToken);
                                categoriesCreated++;
                            }
                            else
                            {
                                // Create category
                                var category = new ProductCategory
                                {
                                    CategoryName = categoryName,
                                    PrescriptionRequired = prescriptionRequired,
                                    DepositRequired = depositRequired,
                                    InstallationRequired = installationRequired,
                                    IsChemical = request.IsChemicalTemplate,
                                    IsActive = isActive
                                };

                                await repository.AddProductCategoryAsync(category, cancellationToken);
                                categoriesCreated++;
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add(new ExcelUploadErrorDto(row, "Categories", "row", $"Error processing row: {ex.Message}"));
                        }
                    }
                }
            }

            await repository.SaveChangesAsync(cancellationToken);

            // Reload categories to get their IDs for product mapping
            var allCategories = await repository.GetProductCategoriesAsync(cancellationToken);
            var categoryMap = allCategories
                .Where(c => c.IsChemical == request.IsChemicalTemplate)
                .ToDictionary(c => c.CategoryName, c => c.Id, StringComparer.OrdinalIgnoreCase);

            // Fetch existing products to handle duplicates (updates instead of inserts)
            var existingProductsList = await repository.GetProductsAsync(null, cancellationToken);
            var existingProductsMap = existingProductsList
                .GroupBy(p => p.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var durationMasters = request.IsChemicalTemplate
                ? new List<RentalDurationMaster>()
                : await repository.GetRentalDurationMastersAsync(activeOnly: true, cancellationToken);

            // Process Products sheet
            if (productsSheet != null)
            {
                var rowCount = productsSheet.Dimension?.Rows ?? 0;
                var productHeaders = CatalogExcelSheet.BuildHeaderMap(productsSheet);
                if (rowCount > 1) // Skip header row
                {
                    for (int row = 2; row <= rowCount; row++)
                    {
                        try
                        {
                            var categoryName = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "category_name", 1);
                            var productName = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "product_name", 2);
                            var brandName = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "brand_name", 3);
                            
                            string? modelName = null;
                            string? shortDescription;
                            string? longDescription;
                            string? dailyRentText = null;
                            string? weeklyRentText = null;
                            string? monthlyRentText = null;
                            string? securityDepositText = null;
                            string? buyPriceText;
                            string? gstPercentText;
                            string? isRentEnabledText = null;
                            string? isBuyEnabledText = null;
                            string? isActiveText;
                            
                            string? vendorDailyRentText = null;
                            string? vendorWeeklyRentText = null;
                            string? vendorMonthlyRentText = null;
                            string? vendorSecurityDepositText = null;
                            string? vendorBuyPriceText = null;
                            
                            string? casNumber = null;
                            string? chemicalFormula = null;
                            string? purityText = null;
                            string? molecularWeightText = null;
                            string? baseUnit = null;
                            string? sdsDocumentUrl = null;
                            string? coaDocumentUrl = null;

                            if (request.IsChemicalTemplate)
                            {
                                shortDescription = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "short_description", 4);
                                longDescription = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "long_description", 5);
                                buyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "buy_price", 6);
                                gstPercentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "gst_percent", 7);
                                casNumber = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "cas_number", 8);
                                chemicalFormula = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "chemical_formula", 9);
                                purityText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "purity_percentage", 10);
                                molecularWeightText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "molecular_weight", 11);
                                baseUnit = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "base_unit", 12);
                                sdsDocumentUrl = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "sds_document_url", 13);
                                coaDocumentUrl = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "coa_document_url", 14);
                                isActiveText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_active", 15);
                                vendorBuyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_buy_price", 16);

                                isRentEnabledText = "false";
                                isBuyEnabledText = "true";
                            }
                            else
                            {
                                // Equipment (current): daily_rent + vendor_daily_rent
                                // Legacy templates with weekly_rent/monthly_rent are still accepted.
                                modelName = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "model_name", 4);
                                shortDescription = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "short_description", 5);
                                longDescription = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "long_description", 6);
                                dailyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "daily_rent", 7);
                                weeklyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "weekly_rent");
                                monthlyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "monthly_rent");
                                // New positional layout (no weekly/monthly): 7 daily, 8 deposit, 9 buy, ...
                                // Legacy positional: 7 weekly, 8 monthly, 9 deposit — detect via headers.
                                var hasDailyHeader = productHeaders.ContainsKey("daily_rent");
                                var hasWeeklyHeader = productHeaders.ContainsKey("weekly_rent");
                                if (hasWeeklyHeader && !hasDailyHeader)
                                {
                                    securityDepositText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "security_deposit", 9);
                                    buyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "buy_price", 10);
                                    gstPercentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "gst_percent", 11);
                                    isRentEnabledText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_rent_enabled", 12);
                                    isBuyEnabledText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_buy_enabled", 13);
                                    isActiveText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_active", 14);
                                    vendorWeeklyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_weekly_rent", 15);
                                    vendorMonthlyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_monthly_rent", 16);
                                    vendorSecurityDepositText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_security_deposit", 17);
                                    vendorBuyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_buy_price", 18);
                                }
                                else
                                {
                                    securityDepositText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "security_deposit", 8);
                                    buyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "buy_price", 9);
                                    gstPercentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "gst_percent", 10);
                                    isRentEnabledText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_rent_enabled", 11);
                                    isBuyEnabledText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_buy_enabled", 12);
                                    isActiveText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "is_active", 13);
                                    vendorDailyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_daily_rent", 14);
                                    vendorWeeklyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_weekly_rent");
                                    vendorMonthlyRentText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_monthly_rent");
                                    vendorSecurityDepositText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_security_deposit", 15);
                                    vendorBuyPriceText = CatalogExcelSheet.Cell(productsSheet, row, productHeaders, "vendor_buy_price", 16);
                                }
                            }

                            // Validate required fields
                            if (string.IsNullOrEmpty(categoryName))
                            {
                                errors.Add(new ExcelUploadErrorDto(row, request.IsChemicalTemplate ? "Chemicals" : "Products", "category_name", "Category name is required."));
                                continue;
                            }

                            if (string.IsNullOrEmpty(productName))
                            {
                                errors.Add(new ExcelUploadErrorDto(row, request.IsChemicalTemplate ? "Chemicals" : "Products", "product_name", "Product name is required."));
                                continue;
                            }

                            // Find category
                            if (!categoryMap.TryGetValue(categoryName, out var categoryId))
                            {
                                errors.Add(new ExcelUploadErrorDto(row, request.IsChemicalTemplate ? "Chemicals" : "Products", "category_name", $"Category '{categoryName}' not found. Create it in the Categories sheet first (matching {(request.IsChemicalTemplate ? "chemical" : "equipment")} catalog)."));
                                continue;
                            }

                            // Parse boolean field
                            bool isActive = string.IsNullOrEmpty(isActiveText) || isActiveText?.ToLower() == "true" || isActiveText?.ToLower() == "yes" || isActiveText == "1";
                            bool isRentEnabled = string.IsNullOrEmpty(isRentEnabledText) || isRentEnabledText?.ToLower() == "true" || isRentEnabledText?.ToLower() == "yes" || isRentEnabledText == "1";
                            bool isBuyEnabled = string.IsNullOrEmpty(isBuyEnabledText) || isBuyEnabledText?.ToLower() == "true" || isBuyEnabledText?.ToLower() == "yes" || isBuyEnabledText == "1";

                            var dailyRent = CatalogExcelSheet.ResolveDailyRate(dailyRentText, weeklyRentText, monthlyRentText);
                            var vendorDailyRent = CatalogExcelSheet.ResolveDailyRate(vendorDailyRentText, vendorWeeklyRentText, vendorMonthlyRentText);
                            if (vendorDailyRent <= 0m && dailyRent > 0m)
                            {
                                vendorDailyRent = dailyRent;
                            }

                            var weeklyRent = dailyRent > 0m ? decimal.Round(dailyRent * 7m, 2, MidpointRounding.AwayFromZero) : 0m;
                            var monthlyRent = dailyRent > 0m ? decimal.Round(dailyRent * 30m, 2, MidpointRounding.AwayFromZero) : 0m;
                            if (dailyRent <= 0m)
                            {
                                if (!decimal.TryParse(weeklyRentText, out weeklyRent)) weeklyRent = 0m;
                                if (!decimal.TryParse(monthlyRentText, out monthlyRent)) monthlyRent = 0m;
                            }

                            if (!decimal.TryParse(securityDepositText, out var securityDeposit)) securityDeposit = 0m;
                            decimal? buyPrice = null;
                            if (decimal.TryParse(buyPriceText, out var buyPriceParsed)) buyPrice = buyPriceParsed;

                            decimal? vendorWeeklyRent = vendorDailyRent > 0m
                                ? decimal.Round(vendorDailyRent * 7m, 2, MidpointRounding.AwayFromZero)
                                : (decimal.TryParse(vendorWeeklyRentText, out var vwr) ? vwr : null);
                            decimal? vendorMonthlyRent = vendorDailyRent > 0m
                                ? decimal.Round(vendorDailyRent * 30m, 2, MidpointRounding.AwayFromZero)
                                : (decimal.TryParse(vendorMonthlyRentText, out var vmr) ? vmr : null);
                            decimal? vendorSecurityDeposit = decimal.TryParse(vendorSecurityDepositText, out var vsd) ? vsd : (decimal?)null;
                            decimal? vendorBuyPrice = decimal.TryParse(vendorBuyPriceText, out var vbp) ? vbp : (decimal?)null;

                            if (!decimal.TryParse(gstPercentText, out var gstPercent)) gstPercent = 18m;

                            if (!request.IsChemicalTemplate && isRentEnabled && dailyRent <= 0m)
                            {
                                errors.Add(new ExcelUploadErrorDto(row, "Products", "daily_rent", "daily_rent is required (and must be > 0) when is_rent_enabled is true."));
                                continue;
                            }

                            // Check for duplicates
                            if (existingProductsMap.TryGetValue(productName, out var existingProduct))
                            {
                                // Update existing product
                                existingProduct.CategoryId = categoryId;
                                existingProduct.BrandName = string.IsNullOrEmpty(brandName) ? null : brandName;
                                existingProduct.ModelName = string.IsNullOrEmpty(modelName) ? null : modelName;
                                existingProduct.ShortDescription = string.IsNullOrEmpty(shortDescription) ? null : shortDescription;
                                existingProduct.LongDescription = string.IsNullOrEmpty(longDescription) ? null : longDescription;
                                existingProduct.DailyRent = Math.Max(0m, dailyRent);
                                existingProduct.WeeklyRent = Math.Max(0m, weeklyRent);
                                existingProduct.MonthlyRent = Math.Max(0m, monthlyRent);
                                existingProduct.SecurityDeposit = Math.Max(0m, securityDeposit);
                                existingProduct.BuyPrice = buyPrice is > 0m ? buyPrice : null;
                                existingProduct.VendorDailyRent = Math.Max(0m, vendorDailyRent);
                                existingProduct.VendorWeeklyRent = Math.Max(0m, vendorWeeklyRent ?? weeklyRent);
                                existingProduct.VendorMonthlyRent = Math.Max(0m, vendorMonthlyRent ?? monthlyRent);
                                existingProduct.VendorSecurityDeposit = Math.Max(0m, vendorSecurityDeposit ?? securityDeposit);
                                existingProduct.VendorBuyPrice = vendorBuyPrice ?? buyPrice;
                                existingProduct.GstPercent = Math.Clamp(gstPercent, 0m, 100m);
                                existingProduct.IsRentEnabled = isRentEnabled;
                                existingProduct.IsBuyEnabled = isBuyEnabled;
                                existingProduct.IsActive = isActive;

                                if (!request.IsChemicalTemplate && isRentEnabled && dailyRent > 0m)
                                {
                                    if (durationMasters.Count == 0)
                                    {
                                        errors.Add(new ExcelUploadErrorDto(row, "Products", "daily_rent", "No active Rental Duration Masters found. Product rates were saved, but the duration price chart was not generated."));
                                    }
                                    else
                                    {
                                        rentalPricingService.ApplyAutomaticPricing(existingProduct, durationMasters);
                                    }
                                }

                                if (variantsLookup.TryGetValue(productName, out var pVariants))
                                {
                                    var existingVariantKeys = existingProduct.Variants?.Select(v => $"{v.Sku}_{v.SizeValue}_{v.SizeUnit}").ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
                                    foreach (var v in pVariants)
                                    {
                                        var key = $"{v.Sku}_{v.SizeValue}_{v.SizeUnit}";
                                        if (!existingVariantKeys.Contains(key))
                                        {
                                            v.ProductId = existingProduct.Id;
                                            existingProduct.Variants ??= new List<ProductVariant>();
                                            existingProduct.Variants.Add(v);
                                        }
                                    }
                                }

                                if (request.IsChemicalTemplate || !string.IsNullOrWhiteSpace(casNumber) || !string.IsNullOrWhiteSpace(chemicalFormula) || !string.IsNullOrWhiteSpace(baseUnit))
                                {
                                    decimal? purity = decimal.TryParse(purityText, out var p) ? p : null;
                                    decimal? molecularWeight = decimal.TryParse(molecularWeightText, out var mw) ? mw : null;

                                    if (existingProduct.ChemicalProperty == null)
                                    {
                                        existingProduct.ChemicalProperty = new ChemicalProperty { Id = Guid.NewGuid(), ProductId = existingProduct.Id };
                                    }

                                    existingProduct.ChemicalProperty.CasNumber = string.IsNullOrWhiteSpace(casNumber) ? null : casNumber;
                                    existingProduct.ChemicalProperty.ChemicalFormula = string.IsNullOrWhiteSpace(chemicalFormula) ? null : chemicalFormula;
                                    existingProduct.ChemicalProperty.PurityPercentage = purity;
                                    existingProduct.ChemicalProperty.MolecularWeight = molecularWeight;
                                    existingProduct.ChemicalProperty.BaseUnit = string.IsNullOrWhiteSpace(baseUnit) ? "Kg" : baseUnit;
                                    existingProduct.ChemicalProperty.SdsDocumentUrl = string.IsNullOrWhiteSpace(sdsDocumentUrl) ? null : sdsDocumentUrl;
                                    existingProduct.ChemicalProperty.CoaDocumentUrl = string.IsNullOrWhiteSpace(coaDocumentUrl) ? null : coaDocumentUrl;
                                }

                                await repository.UpdateProductAsync(existingProduct, cancellationToken);
                                productsCreated++;
                            }
                            else
                            {
                                // Create new product
                                var product = new Product
                                {
                                    Id = Guid.CreateVersion7(),
                                    CategoryId = categoryId,
                                    ProductName = productName,
                                    BrandName = string.IsNullOrEmpty(brandName) ? null : brandName,
                                    ModelName = string.IsNullOrEmpty(modelName) ? null : modelName,
                                    ShortDescription = string.IsNullOrEmpty(shortDescription) ? null : shortDescription,
                                    LongDescription = string.IsNullOrEmpty(longDescription) ? null : longDescription,
                                    DailyRent = Math.Max(0m, dailyRent),
                                    WeeklyRent = Math.Max(0m, weeklyRent),
                                    MonthlyRent = Math.Max(0m, monthlyRent),
                                    SecurityDeposit = Math.Max(0m, securityDeposit),
                                    BuyPrice = buyPrice is > 0m ? buyPrice : null,
                                    VendorDailyRent = Math.Max(0m, vendorDailyRent),
                                    VendorWeeklyRent = Math.Max(0m, vendorWeeklyRent ?? weeklyRent),
                                    VendorMonthlyRent = Math.Max(0m, vendorMonthlyRent ?? monthlyRent),
                                    VendorSecurityDeposit = Math.Max(0m, vendorSecurityDeposit ?? securityDeposit),
                                    VendorBuyPrice = vendorBuyPrice ?? buyPrice,
                                    GstPercent = Math.Clamp(gstPercent, 0m, 100m),
                                    IsRentEnabled = isRentEnabled,
                                    IsBuyEnabled = isBuyEnabled,
                                    IsActive = isActive,
                                    Variants = new List<ProductVariant>(),
                                    RentalPricingPlans = new List<ProductRentalPricingPlan>()
                                };

                                if (!request.IsChemicalTemplate && isRentEnabled && dailyRent > 0m)
                                {
                                    if (durationMasters.Count == 0)
                                    {
                                        errors.Add(new ExcelUploadErrorDto(row, "Products", "daily_rent", "No active Rental Duration Masters found. Product rates were saved, but the duration price chart was not generated."));
                                    }
                                    else
                                    {
                                        rentalPricingService.ApplyAutomaticPricing(product, durationMasters);
                                    }
                                }

                                if (variantsLookup.TryGetValue(productName, out var pVariants))
                                {
                                    foreach (var v in pVariants)
                                    {
                                        v.ProductId = product.Id;
                                        product.Variants.Add(v);
                                    }
                                }

                                if (request.IsChemicalTemplate || !string.IsNullOrWhiteSpace(casNumber) || !string.IsNullOrWhiteSpace(chemicalFormula) || !string.IsNullOrWhiteSpace(baseUnit))
                                {
                                    decimal? purity = decimal.TryParse(purityText, out var p) ? p : null;
                                    decimal? molecularWeight = decimal.TryParse(molecularWeightText, out var mw) ? mw : null;

                                    product.ChemicalProperty = new ChemicalProperty
                                    {
                                        Id = Guid.NewGuid(),
                                        ProductId = product.Id,
                                        CasNumber = string.IsNullOrWhiteSpace(casNumber) ? null : casNumber,
                                        ChemicalFormula = string.IsNullOrWhiteSpace(chemicalFormula) ? null : chemicalFormula,
                                        PurityPercentage = purity,
                                        MolecularWeight = molecularWeight,
                                        BaseUnit = string.IsNullOrWhiteSpace(baseUnit) ? "Kg" : baseUnit,
                                        SdsDocumentUrl = string.IsNullOrWhiteSpace(sdsDocumentUrl) ? null : sdsDocumentUrl,
                                        CoaDocumentUrl = string.IsNullOrWhiteSpace(coaDocumentUrl) ? null : coaDocumentUrl
                                    };
                                }

                                await repository.AddProductAsync(product, cancellationToken);
                                productsCreated++;
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add(new ExcelUploadErrorDto(row, request.IsChemicalTemplate ? "Chemicals" : "Products", "row", $"Error processing row: {ex.Message}"));
                        }
                    }
                }
            }

            await repository.SaveChangesAsync(cancellationToken);

            return Result.Success(new ExcelUploadResponseDto(
                errors.Count == 0,
                errors,
                categoriesCreated,
                productsCreated));
        }
        catch (Exception ex)
        {
            return Result.Failure<ExcelUploadResponseDto>(new Error("excel.upload_failed", $"Failed to process Excel file: {ex.Message}", ErrorCategory.Validation));
        }
    }
}

internal static class CatalogExcelSheet
{
    public static Dictionary<string, int> BuildHeaderMap(ExcelWorksheet sheet)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var cols = sheet.Dimension?.Columns ?? 0;
        for (var c = 1; c <= cols; c++)
        {
            var header = sheet.Cells[1, c].Text?.Trim();
            if (!string.IsNullOrEmpty(header) && !map.ContainsKey(header))
            {
                map[header] = c;
            }
        }
        return map;
    }

    public static string? Cell(
        ExcelWorksheet sheet,
        int row,
        IReadOnlyDictionary<string, int> headers,
        string headerName,
        int? positionalFallback = null)
    {
        if (headers.TryGetValue(headerName, out var namedCol))
        {
            return sheet.Cells[row, namedCol].Text?.Trim();
        }

        if (positionalFallback is > 0)
        {
            return sheet.Cells[row, positionalFallback.Value].Text?.Trim();
        }

        return null;
    }

    public static decimal ResolveDailyRate(string? dailyText, string? weeklyText, string? monthlyText)
    {
        if (decimal.TryParse(dailyText, out var daily) && daily > 0m)
        {
            return decimal.Round(daily, 2, MidpointRounding.AwayFromZero);
        }

        if (decimal.TryParse(weeklyText, out var weekly) && weekly > 0m)
        {
            return decimal.Round(weekly / 7m, 2, MidpointRounding.AwayFromZero);
        }

        if (decimal.TryParse(monthlyText, out var monthly) && monthly > 0m)
        {
            return decimal.Round(monthly / 30m, 2, MidpointRounding.AwayFromZero);
        }

        return 0m;
    }
}

// Download existing catalog data as Excel
public sealed record DownloadCatalogExcelQuery(bool IsChemicalTemplate = false) : IQuery<byte[]>;

internal sealed class DownloadCatalogExcelQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<DownloadCatalogExcelQuery, byte[]>
{
    public async Task<Result<byte[]>> Handle(DownloadCatalogExcelQuery request, CancellationToken cancellationToken)
    {
        try
        {
            ExcelPackage.License.SetNonCommercialPersonal("Prilixor");
            using var package = new ExcelPackage();

            var categories = (await repository.GetProductCategoriesAsync(cancellationToken))
                .Where(c => c.IsChemical == request.IsChemicalTemplate)
                .ToList();
            var products = CatalogExcelScope.ProductsInCategories(
                await repository.GetProductsAsync(null, cancellationToken),
                categories);

            // Create Categories sheet
            var categoriesSheet = package.Workbook.Worksheets.Add("Categories");
            categoriesSheet.Cells[1, 1].Value = "category_name";
            categoriesSheet.Cells[1, 2].Value = "prescription_required";
            categoriesSheet.Cells[1, 3].Value = "deposit_required";
            categoriesSheet.Cells[1, 4].Value = "installation_required";
            categoriesSheet.Cells[1, 5].Value = "is_active";

            // Style header row
            using (var headerRange = categoriesSheet.Cells[1, 1, 1, 5])
            {
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
            }

            // Add category data
            var row = 2;
            foreach (var category in categories)
            {
                categoriesSheet.Cells[row, 1].Value = category.CategoryName;
                categoriesSheet.Cells[row, 2].Value = category.PrescriptionRequired;
                categoriesSheet.Cells[row, 3].Value = category.DepositRequired;
                categoriesSheet.Cells[row, 4].Value = category.InstallationRequired;
                categoriesSheet.Cells[row, 5].Value = category.IsActive;
                row++;
            }

            // Auto-fit columns
            categoriesSheet.Cells[1, 1, 1, 5].AutoFitColumns();

            // Create Products/Chemicals sheet
            var sheetName = request.IsChemicalTemplate ? "Chemicals" : "Products";
            var productsSheet = package.Workbook.Worksheets.Add(sheetName);
            
            if (request.IsChemicalTemplate)
            {
                productsSheet.Cells[1, 1].Value = "category_name";
                productsSheet.Cells[1, 2].Value = "product_name";
                productsSheet.Cells[1, 3].Value = "brand_name";
                productsSheet.Cells[1, 4].Value = "short_description";
                productsSheet.Cells[1, 5].Value = "long_description";
                productsSheet.Cells[1, 6].Value = "buy_price";
                productsSheet.Cells[1, 7].Value = "gst_percent";
                productsSheet.Cells[1, 8].Value = "cas_number";
                productsSheet.Cells[1, 9].Value = "chemical_formula";
                productsSheet.Cells[1, 10].Value = "purity_percentage";
                productsSheet.Cells[1, 11].Value = "molecular_weight";
                productsSheet.Cells[1, 12].Value = "base_unit";
                productsSheet.Cells[1, 13].Value = "sds_document_url";
                productsSheet.Cells[1, 14].Value = "coa_document_url";
                productsSheet.Cells[1, 15].Value = "is_active";
                productsSheet.Cells[1, 16].Value = "vendor_buy_price";

                using (var headerRange = productsSheet.Cells[1, 1, 1, 16])
                {
                    headerRange.Style.Font.Bold = true;
                    headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                    headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                }

                row = 2;
                foreach (var product in products)
                {
                    var category = categories.FirstOrDefault(c => c.Id == product.CategoryId);
                    productsSheet.Cells[row, 1].Value = category?.CategoryName ?? "";
                    productsSheet.Cells[row, 2].Value = product.ProductName;
                    productsSheet.Cells[row, 3].Value = product.BrandName;
                    productsSheet.Cells[row, 4].Value = product.ShortDescription;
                    productsSheet.Cells[row, 5].Value = product.LongDescription;
                    productsSheet.Cells[row, 6].Value = product.BuyPrice;
                    productsSheet.Cells[row, 7].Value = product.GstPercent;
                    productsSheet.Cells[row, 8].Value = product.ChemicalProperty?.CasNumber;
                    productsSheet.Cells[row, 9].Value = product.ChemicalProperty?.ChemicalFormula;
                    productsSheet.Cells[row, 10].Value = product.ChemicalProperty?.PurityPercentage;
                    productsSheet.Cells[row, 11].Value = product.ChemicalProperty?.MolecularWeight;
                    productsSheet.Cells[row, 12].Value = product.ChemicalProperty?.BaseUnit;
                    productsSheet.Cells[row, 13].Value = product.ChemicalProperty?.SdsDocumentUrl;
                    productsSheet.Cells[row, 14].Value = product.ChemicalProperty?.CoaDocumentUrl;
                    productsSheet.Cells[row, 15].Value = product.IsActive;
                    productsSheet.Cells[row, 16].Value = product.VendorBuyPrice;
                    row++;
                }
                productsSheet.Cells[1, 1, 1, 16].AutoFitColumns();
            }
            else
            {
                // Align with Admin UI: daily rate is the source of truth; weekly/monthly derived on save/import.
                productsSheet.Cells[1, 1].Value = "category_name";
                productsSheet.Cells[1, 2].Value = "product_name";
                productsSheet.Cells[1, 3].Value = "brand_name";
                productsSheet.Cells[1, 4].Value = "model_name";
                productsSheet.Cells[1, 5].Value = "short_description";
                productsSheet.Cells[1, 6].Value = "long_description";
                productsSheet.Cells[1, 7].Value = "daily_rent";
                productsSheet.Cells[1, 8].Value = "security_deposit";
                productsSheet.Cells[1, 9].Value = "buy_price";
                productsSheet.Cells[1, 10].Value = "gst_percent";
                productsSheet.Cells[1, 11].Value = "is_rent_enabled";
                productsSheet.Cells[1, 12].Value = "is_buy_enabled";
                productsSheet.Cells[1, 13].Value = "is_active";
                productsSheet.Cells[1, 14].Value = "vendor_daily_rent";
                productsSheet.Cells[1, 15].Value = "vendor_security_deposit";
                productsSheet.Cells[1, 16].Value = "vendor_buy_price";

                using (var headerRange = productsSheet.Cells[1, 1, 1, 16])
                {
                    headerRange.Style.Font.Bold = true;
                    headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                    headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                }

                row = 2;
                foreach (var product in products)
                {
                    var category = categories.FirstOrDefault(c => c.Id == product.CategoryId);
                    productsSheet.Cells[row, 1].Value = category?.CategoryName ?? "";
                    productsSheet.Cells[row, 2].Value = product.ProductName;
                    productsSheet.Cells[row, 3].Value = product.BrandName;
                    productsSheet.Cells[row, 4].Value = product.ModelName;
                    productsSheet.Cells[row, 5].Value = product.ShortDescription;
                    productsSheet.Cells[row, 6].Value = product.LongDescription;
                    productsSheet.Cells[row, 7].Value = product.DailyRent;
                    productsSheet.Cells[row, 8].Value = product.SecurityDeposit;
                    productsSheet.Cells[row, 9].Value = product.BuyPrice;
                    productsSheet.Cells[row, 10].Value = product.GstPercent;
                    productsSheet.Cells[row, 11].Value = product.IsRentEnabled;
                    productsSheet.Cells[row, 12].Value = product.IsBuyEnabled;
                    productsSheet.Cells[row, 13].Value = product.IsActive;
                    productsSheet.Cells[row, 14].Value = product.VendorDailyRent;
                    productsSheet.Cells[row, 15].Value = product.VendorSecurityDeposit;
                    productsSheet.Cells[row, 16].Value = product.VendorBuyPrice;
                    row++;
                }
                productsSheet.Cells[1, 1, 1, 16].AutoFitColumns();
            }

            // Variants (packaging sizes) are chemical-only. Equipment sample Excel has Categories + Products only.
            if (CatalogExcelScope.IncludeVariantsSheet(request.IsChemicalTemplate))
            {
                var downloadVariantsSheet = package.Workbook.Worksheets.Add("Variants");
                downloadVariantsSheet.Cells[1, 1].Value = "product_name";
                downloadVariantsSheet.Cells[1, 2].Value = "sku";
                downloadVariantsSheet.Cells[1, 3].Value = "size_value";
                downloadVariantsSheet.Cells[1, 4].Value = "size_unit";
                downloadVariantsSheet.Cells[1, 5].Value = "vendor_price";
                downloadVariantsSheet.Cells[1, 6].Value = "buy_price";
                downloadVariantsSheet.Cells[1, 7].Value = "is_active";

                using (var headerRange = downloadVariantsSheet.Cells[1, 1, 1, 7])
                {
                    headerRange.Style.Font.Bold = true;
                    headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                    headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                }

                var variantRow = 2;
                foreach (var product in products)
                {
                    if (product.Variants == null || product.Variants.Count == 0)
                    {
                        continue;
                    }

                    foreach (var v in product.Variants)
                    {
                        downloadVariantsSheet.Cells[variantRow, 1].Value = product.ProductName;
                        downloadVariantsSheet.Cells[variantRow, 2].Value = v.Sku;
                        downloadVariantsSheet.Cells[variantRow, 3].Value = v.SizeValue;
                        downloadVariantsSheet.Cells[variantRow, 4].Value = v.SizeUnit;
                        downloadVariantsSheet.Cells[variantRow, 5].Value = v.VendorPrice;
                        downloadVariantsSheet.Cells[variantRow, 6].Value = v.BuyPrice;
                        downloadVariantsSheet.Cells[variantRow, 7].Value = v.IsActive;
                        variantRow++;
                    }
                }
                downloadVariantsSheet.Cells[1, 1, 1, 7].AutoFitColumns();
            }

            // Save to byte array
            var excelData = package.GetAsByteArray();
            return Result.Success(excelData);
        }
        catch (Exception ex)
        {
            return Result.Failure<byte[]>(new Error("excel.download_failed", $"Failed to generate Excel file: {ex.Message}"));
        }
    }
}
