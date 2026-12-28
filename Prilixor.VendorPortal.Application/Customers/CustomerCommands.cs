using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;
using Prilixor.VendorPortal.Application.Onboarding;
using Prilixor.VendorPortal.Domain.Legal;
using Prilixor.VendorPortal.Application.Services;
using Prilixor.VendorPortal.Domain.Customers;
using Prilixor.VendorPortal.Domain.Options;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;

namespace Prilixor.VendorPortal.Application.Customers;

public sealed record CustomerRegisteredDto(
    Guid Id,
    string? Email,
    string FullName,
    bool RequiresPhoneOtp,
    bool RequiresEmailVerification);

public sealed record RegisterCustomerCommand(
    string? Email,
    string Password,
    string FullName,
    string? Phone,
    bool AcceptedLegal = false,
    string? SourceSurface = null,
    IReadOnlyList<string>? AcceptedSlugs = null,
    string? IpAddress = null,
    string? UserAgent = null)
    : ICommand<CustomerRegisteredDto>;

public sealed class RegisterCustomerCommandValidator : AbstractValidator<RegisterCustomerCommand>
{
    public RegisterCustomerCommandValidator()
    {
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(200)
            .Must(name => name.All(ch => char.IsLetter(ch) || char.IsWhiteSpace(ch) || ch is '.' or '-' or '\''))
            .WithMessage("Full name can only contain letters, spaces, dots, hyphens, and apostrophes.");
        RuleFor(x => x.Phone)
            .NotEmpty()
            .WithMessage("Phone number is required.")
            .Must(p => IndianMobilePhone.IsValid(p))
            .WithMessage(IndianMobilePhone.InvalidMessage);
        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

internal sealed class RegisterCustomerCommandHandler(
    ICustomerRepository customers,
    IPasswordHasherService passwordHasher,
    ILegalAcceptanceRecorder legalAcceptances,
    IPlatformSmsSettingsService smsSettings,
    ILogger<RegisterCustomerCommandHandler> logger)
    : ICommandHandler<RegisterCustomerCommand, CustomerRegisteredDto>
{
    public async Task<Result<CustomerRegisteredDto>> Handle(RegisterCustomerCommand request, CancellationToken cancellationToken)
    {
        // Opaque conflict message on signup (avoid email/phone account enumeration).
        const string conflictMessage =
            "Registration failed. If an account with this email or phone number exists, please try logging in.";

        var hasEmail = !string.IsNullOrWhiteSpace(request.Email);
        var hasPhone = !string.IsNullOrWhiteSpace(request.Phone);
        if (!hasPhone)
        {
            return Result.Failure<CustomerRegisteredDto>(new Error(
                "customers.phone_required",
                "Phone number is required.",
                ErrorCategory.Validation));
        }

        var acceptanceGate = await legalAcceptances.BuildRegisterAcceptancesAsync(
            LegalCatalog.ActorTypes.Customer,
            Guid.Empty,
            request.SourceSurface,
            request.AcceptedLegal,
            request.AcceptedSlugs,
            request.IpAddress,
            request.UserAgent,
            cancellationToken);
        if (!acceptanceGate.IsSuccess)
            return Result.Failure<CustomerRegisteredDto>(acceptanceGate.Errors);

        string? email = null;
        if (hasEmail)
        {
            if (!CustomerEmail.TryNormalize(request.Email, out var normalizedEmail))
            {
                return Result.Failure<CustomerRegisteredDto>(new Error(
                    "customers.invalid_email",
                    "Enter a valid email address.",
                    ErrorCategory.Validation));
            }

            email = normalizedEmail;
            var existing = await customers.GetCustomerByEmailAsync(email, cancellationToken);
            if (existing is not null)
            {
                return Result.Failure<CustomerRegisteredDto>(new Error(
                    "customers.email_exists",
                    conflictMessage,
                    ErrorCategory.Validation));
            }
        }

        string? phone = null;
        if (hasPhone)
        {
            if (!IndianMobilePhone.TryNormalize(request.Phone, out phone))
            {
                return Result.Failure<CustomerRegisteredDto>(new Error(
                    "customers.invalid_phone",
                    IndianMobilePhone.InvalidMessage,
                    ErrorCategory.Validation));
            }

            var phoneOwner = await customers.GetCustomerByPhoneAsync(phone, cancellationToken);
            if (phoneOwner is not null)
            {
                return Result.Failure<CustomerRegisteredDto>(new Error(
                    "customers.phone_exists",
                    conflictMessage,
                    ErrorCategory.Validation));
            }
        }

        // Phone is required for new customers. SMS OTP follows the admin phone-OTP switch.
        // Email remains optional (column stays nullable — no DB schema change).
        var requiresPhoneOtp = await smsSettings.IsPhoneOtpEnabledAsync(cancellationToken);
        var requiresEmailVerification = false;

        var entity = new Customer
        {
            Email = email,
            PasswordHash = passwordHasher.HashPassword(request.Password),
            FullName = request.FullName.Trim(),
            Phone = phone,
            PhoneVerifiedAt = null,
            IsEmailVerified = true,
            EmailVerificationToken = null,
            EmailVerificationTokenExpiresAt = null,
        };

        await customers.AddCustomerAsync(entity, cancellationToken);
        try
        {
            await customers.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (IsUniqueConstraintViolation(ex))
        {
            return Result.Failure<CustomerRegisteredDto>(new Error(
                "customers.identifier_exists",
                conflictMessage,
                ErrorCategory.Validation));
        }

        var acceptances = acceptanceGate.Value
            .Select(row =>
            {
                row.ActorId = entity.Id;
                return row;
            })
            .ToList();
        try
        {
            await legalAcceptances.SaveAcceptancesAsync(acceptances, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist legal acceptances for customer {CustomerId}", entity.Id);
        }

        await customers.AddCustomerNotificationAsync(
            new CustomerNotification
            {
                Id = Guid.NewGuid(),
                CustomerId = entity.Id,
                Title = "Welcome to the portal",
                Body = "Browse listings and request your first rental.",
                NotificationType = CustomerNotificationTypes.Welcome,
            },
            cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        return Result.Success(new CustomerRegisteredDto(
            entity.Id,
            entity.Email,
            entity.FullName,
            requiresPhoneOtp,
            requiresEmailVerification));
    }

    private static bool IsUniqueConstraintViolation(Exception ex)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException!)
        {
            var msg = cur.Message ?? string.Empty;
            if (msg.Contains("23505", StringComparison.Ordinal)
                || msg.Contains("ux_customers_email", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("ux_customers_phone", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("unique constraint", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

public sealed record CustomerProfileDto(
    Guid Id,
    string? Email,
    string FullName,
    string? Phone,
    bool IsPhoneVerified = false,
    bool IsEmailVerified = false,
    string? ProfilePhotoUrl = null);

internal static class CustomerProfileMapping
{
    public static CustomerProfileDto ToDto(Customer c, IVendorFileUrlResolver fileUrlResolver) =>
        new(
            c.Id,
            c.Email,
            c.FullName,
            c.Phone,
            c.PhoneVerifiedAt.HasValue,
            c.IsEmailVerified,
            ProfilePhotoRules.ResolveUrl(c.ProfilePhotoUrl, fileUrlResolver));
}

public sealed record GetCustomerProfileQuery(Guid CustomerId) : IQuery<CustomerProfileDto>;

internal sealed class GetCustomerProfileQueryHandler(
    ICustomerRepository customers,
    IVendorFileUrlResolver fileUrlResolver)
    : IQueryHandler<GetCustomerProfileQuery, CustomerProfileDto>
{
    public async Task<Result<CustomerProfileDto>> Handle(GetCustomerProfileQuery request, CancellationToken cancellationToken)
    {
        var c = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (c is null || c.IsDeleted)
            return Result.Failure<CustomerProfileDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        return Result.Success(CustomerProfileMapping.ToDto(c, fileUrlResolver));
    }
}

public sealed record UpdateCustomerProfileCommand(
    Guid CustomerId,
    string FullName,
    string? Phone,
    string? Email = null) : ICommand<CustomerProfileDto>;

public sealed class UpdateCustomerProfileCommandValidator : AbstractValidator<UpdateCustomerProfileCommand>
{
    public UpdateCustomerProfileCommandValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(200)
            .Must(name => name.All(ch => char.IsLetter(ch) || char.IsWhiteSpace(ch) || ch is '.' or '-' or '\''))
            .WithMessage("Full name can only contain letters, spaces, dots, hyphens, and apostrophes.");
        RuleFor(x => x.Phone)
            .Must(p => string.IsNullOrWhiteSpace(p) || IndianMobilePhone.IsValid(p))
            .WithMessage(IndianMobilePhone.InvalidMessage);
        RuleFor(x => x.Email)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}

internal sealed class UpdateCustomerProfileCommandHandler(
    ICustomerRepository customers,
    IEmailService emailService,
    IConfiguration configuration,
    IVendorFileUrlResolver fileUrlResolver,
    ILogger<UpdateCustomerProfileCommandHandler> logger)
    : ICommandHandler<UpdateCustomerProfileCommand, CustomerProfileDto>
{
    public async Task<Result<CustomerProfileDto>> Handle(UpdateCustomerProfileCommand request, CancellationToken cancellationToken)
    {
        var c = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (c is null || c.IsDeleted)
            return Result.Failure<CustomerProfileDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        c.FullName = request.FullName.Trim();

        // Phone-only accounts may add an email once; existing email cannot be changed here.
        var hadEmail = !string.IsNullOrWhiteSpace(c.Email);
        var emailAdded = false;
        if (!hadEmail && !string.IsNullOrWhiteSpace(request.Email))
        {
            if (!CustomerEmail.TryNormalize(request.Email, out var normalizedEmail))
            {
                return Result.Failure<CustomerProfileDto>(new Error(
                    "customers.invalid_email",
                    "Enter a valid email address.",
                    ErrorCategory.Validation));
            }

            var emailOwner = await customers.GetCustomerByEmailAsync(normalizedEmail, cancellationToken);
            if (emailOwner is not null && emailOwner.Id != c.Id)
            {
                return Result.Failure<CustomerProfileDto>(new Error(
                    "customers.email_exists",
                    "This email can't be used. Enter a different email address.",
                    ErrorCategory.Validation));
            }

            c.Email = normalizedEmail;
            c.IsEmailVerified = false;
            c.EmailVerificationToken = VerificationTokenGenerator.GenerateSecureToken();
            c.EmailVerificationTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(24);
            emailAdded = true;
        }
        else if (hadEmail && !string.IsNullOrWhiteSpace(request.Email))
        {
            var requested = CustomerEmail.Normalize(request.Email);
            var current = CustomerEmail.Normalize(c.Email);
            if (!string.Equals(requested, current, StringComparison.Ordinal))
            {
                return Result.Failure<CustomerProfileDto>(new Error(
                    "customers.email_locked",
                    "Email cannot be changed from Settings. Contact support if you need to update it.",
                    ErrorCategory.Validation));
            }
        }

        if (string.IsNullOrWhiteSpace(request.Phone))
        {
            if (string.IsNullOrWhiteSpace(c.Email))
            {
                return Result.Failure<CustomerProfileDto>(new Error(
                    "customers.identifier_required",
                    "Keep a phone number on the account, or add an email first.",
                    ErrorCategory.Validation));
            }

            if (!string.IsNullOrWhiteSpace(c.Phone))
                c.PhoneVerifiedAt = null;
            c.Phone = null;
        }
        else if (!IndianMobilePhone.TryNormalize(request.Phone, out var phone))
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.invalid_phone",
                IndianMobilePhone.InvalidMessage,
                ErrorCategory.Validation));
        }
        else
        {
            var phoneOwner = await customers.GetCustomerByPhoneAsync(phone, cancellationToken);
            if (phoneOwner is not null && phoneOwner.Id != c.Id)
            {
                return Result.Failure<CustomerProfileDto>(new Error(
                    "customers.phone_exists",
                    IndianMobilePhone.UnavailableMessage,
                    ErrorCategory.Validation));
            }

            if (!string.Equals(c.Phone, phone, StringComparison.Ordinal))
                c.PhoneVerifiedAt = null;
            c.Phone = phone;
        }

        await customers.UpdateCustomerAsync(c, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        if (emailAdded && !string.IsNullOrWhiteSpace(c.Email) && !string.IsNullOrWhiteSpace(c.EmailVerificationToken))
        {
            try
            {
                var frontendUrl = configuration["FrontendUrl"] ?? "https://blinksmed.com";
                var verificationLink =
                    $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(c.EmailVerificationToken)}&portal=customer";
                var body = EmailTemplates.VendorEmailVerificationRequested(
                    c.Email,
                    verificationLink,
                    c.FullName);
                await emailService.SendEmailAsync(c.Email, "Verify Your Email Address", body, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to send customer email verification after profile update to {Email}", c.Email);
            }
        }

        return Result.Success(CustomerProfileMapping.ToDto(c, fileUrlResolver));
    }
}

public sealed record CustomerAddressDto(
    Guid Id,
    string? Label,
    string Line1,
    string City,
    string State,
    string Postal,
    decimal? Latitude,
    decimal? Longitude,
    bool IsDefault);

public sealed record GetCustomerAddressesQuery(Guid CustomerId) : IQuery<List<CustomerAddressDto>>;

internal sealed class GetCustomerAddressesQueryHandler(ICustomerRepository customers)
    : IQueryHandler<GetCustomerAddressesQuery, List<CustomerAddressDto>>
{
    public async Task<Result<List<CustomerAddressDto>>> Handle(GetCustomerAddressesQuery request, CancellationToken cancellationToken)
    {
        var list = await customers.GetCustomerAddressesAsync(request.CustomerId, cancellationToken);
        return Result.Success(list.ConvertAll(a =>
            new CustomerAddressDto(a.Id, a.Label, a.Line1, a.City, a.State, a.Postal, a.Latitude, a.Longitude, a.IsDefault)));
    }
}

public sealed record AddCustomerAddressCommand(
    Guid CustomerId,
    string? Label,
    string Line1,
    string City,
    string State,
    string Postal,
    decimal? Latitude,
    decimal? Longitude,
    bool SetAsDefault)
    : ICommand<CustomerAddressDto>;

public sealed class AddCustomerAddressCommandValidator : AbstractValidator<AddCustomerAddressCommand>
{
    public AddCustomerAddressCommandValidator()
    {
        RuleFor(x => x.Line1).NotEmpty().MaximumLength(500);
        RuleFor(x => x.City).NotEmpty().MaximumLength(120);
        RuleFor(x => x.State).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Postal)
            .NotEmpty()
            .MaximumLength(30)
            .Must(IndianPostalCode.IsValid)
            .WithMessage(IndianPostalCode.InvalidMessage);
        RuleFor(x => x.Latitude)
            .NotNull()
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
        RuleFor(x => x.Longitude)
            .NotNull()
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
        RuleFor(x => x.Latitude!.Value)
            .InclusiveBetween(-90m, 90m)
            .When(x => x.Latitude.HasValue)
            .WithMessage("Please set a valid map pin latitude.");
        RuleFor(x => x.Longitude!.Value)
            .InclusiveBetween(-180m, 180m)
            .When(x => x.Longitude.HasValue)
            .WithMessage("Please set a valid map pin longitude.");
        RuleFor(x => x)
            .Must(x => !(x.Latitude is 0m && x.Longitude is 0m))
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
    }
}

internal sealed class AddCustomerAddressCommandHandler(ICustomerRepository customers)
    : ICommandHandler<AddCustomerAddressCommand, CustomerAddressDto>
{
    public async Task<Result<CustomerAddressDto>> Handle(AddCustomerAddressCommand request, CancellationToken cancellationToken)
    {
        var c = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (c is null || c.IsDeleted)
            return Result.Failure<CustomerAddressDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        if (!request.Latitude.HasValue || !request.Longitude.HasValue ||
            (request.Latitude.Value == 0m && request.Longitude.Value == 0m))
        {
            return Result.Failure<CustomerAddressDto>(new Error(
                "customers.address_pin_required",
                "Place the pin on the map before saving. Address text alone is not enough for delivery.",
                ErrorCategory.Validation));
        }

        if (request.SetAsDefault)
        {
            var existing = await customers.GetCustomerAddressesAsync(request.CustomerId, cancellationToken);
            foreach (var a in existing.Where(x => x.IsDefault))
            {
                a.IsDefault = false;
                await customers.UpdateCustomerAddressAsync(a, cancellationToken);
            }
        }

        var addr = new CustomerAddress
        {
            CustomerId = request.CustomerId,
            Label = string.IsNullOrWhiteSpace(request.Label) ? null : request.Label.Trim(),
            Line1 = request.Line1.Trim(),
            City = request.City.Trim(),
            State = request.State.Trim(),
            Postal = IndianPostalCode.TryNormalize(request.Postal, out var postal) ? postal : request.Postal.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            IsDefault = request.SetAsDefault,
        };

        await customers.AddCustomerAddressAsync(addr, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        return Result.Success(new CustomerAddressDto(
            addr.Id,
            addr.Label,
            addr.Line1,
            addr.City,
            addr.State,
            addr.Postal,
            addr.Latitude,
            addr.Longitude,
            addr.IsDefault));
    }
}

public sealed record UpdateCustomerAddressCommand(
    Guid CustomerId,
    Guid AddressId,
    string? Label,
    string Line1,
    string City,
    string State,
    string Postal,
    decimal? Latitude,
    decimal? Longitude,
    bool SetAsDefault)
    : ICommand<CustomerAddressDto>;

public sealed class UpdateCustomerAddressCommandValidator : AbstractValidator<UpdateCustomerAddressCommand>
{
    public UpdateCustomerAddressCommandValidator()
    {
        RuleFor(x => x.Line1).NotEmpty().MaximumLength(500);
        RuleFor(x => x.City).NotEmpty().MaximumLength(120);
        RuleFor(x => x.State).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Postal)
            .NotEmpty()
            .MaximumLength(30)
            .Must(IndianPostalCode.IsValid)
            .WithMessage(IndianPostalCode.InvalidMessage);
        RuleFor(x => x.Latitude)
            .NotNull()
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
        RuleFor(x => x.Longitude)
            .NotNull()
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
        RuleFor(x => x.Latitude!.Value)
            .InclusiveBetween(-90m, 90m)
            .When(x => x.Latitude.HasValue)
            .WithMessage("Please set a valid map pin latitude.");
        RuleFor(x => x.Longitude!.Value)
            .InclusiveBetween(-180m, 180m)
            .When(x => x.Longitude.HasValue)
            .WithMessage("Please set a valid map pin longitude.");
        RuleFor(x => x)
            .Must(x => !(x.Latitude is 0m && x.Longitude is 0m))
            .WithErrorCode("customers.address_pin_required")
            .WithMessage("Place the pin on the map before saving. Address text alone is not enough for delivery.");
    }
}

internal sealed class UpdateCustomerAddressCommandHandler(ICustomerRepository customers)
    : ICommandHandler<UpdateCustomerAddressCommand, CustomerAddressDto>
{
    public async Task<Result<CustomerAddressDto>> Handle(UpdateCustomerAddressCommand request, CancellationToken cancellationToken)
    {
        var c = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (c is null || c.IsDeleted)
            return Result.Failure<CustomerAddressDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        var addr = await customers.GetCustomerAddressByIdAsync(request.CustomerId, request.AddressId, cancellationToken);
        if (addr is null)
            return Result.Failure<CustomerAddressDto>(new Error("customers.address_not_found", "Address not found.", ErrorCategory.NotFound));

        if (!request.Latitude.HasValue || !request.Longitude.HasValue ||
            (request.Latitude.Value == 0m && request.Longitude.Value == 0m))
        {
            return Result.Failure<CustomerAddressDto>(new Error(
                "customers.address_pin_required",
                "Place the pin on the map before saving. Address text alone is not enough for delivery.",
                ErrorCategory.Validation));
        }

        if (request.SetAsDefault)
        {
            var existing = await customers.GetCustomerAddressesAsync(request.CustomerId, cancellationToken);
            foreach (var a in existing.Where(x => x.IsDefault && x.Id != request.AddressId))
            {
                a.IsDefault = false;
                await customers.UpdateCustomerAddressAsync(a, cancellationToken);
            }
        }

        addr.Label = string.IsNullOrWhiteSpace(request.Label) ? null : request.Label.Trim();
        addr.Line1 = request.Line1.Trim();
        addr.City = request.City.Trim();
        addr.State = request.State.Trim();
        addr.Postal = IndianPostalCode.TryNormalize(request.Postal, out var postal) ? postal : request.Postal.Trim();
        addr.Latitude = request.Latitude;
        addr.Longitude = request.Longitude;
        addr.IsDefault = request.SetAsDefault;

        await customers.UpdateCustomerAddressAsync(addr, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        return Result.Success(new CustomerAddressDto(
            addr.Id,
            addr.Label,
            addr.Line1,
            addr.City,
            addr.State,
            addr.Postal,
            addr.Latitude,
            addr.Longitude,
            addr.IsDefault));
    }
}

public sealed record DeleteCustomerAddressCommand(Guid CustomerId, Guid AddressId) : ICommand;

internal sealed class DeleteCustomerAddressCommandHandler(ICustomerRepository customers)
    : ICommandHandler<DeleteCustomerAddressCommand>
{
    public async Task<Result> Handle(DeleteCustomerAddressCommand request, CancellationToken cancellationToken)
    {
        var a = await customers.GetCustomerAddressByIdAsync(request.CustomerId, request.AddressId, cancellationToken);
        if (a is null)
            return Result.Failure(new Error("customers.address_not_found", "Address not found.", ErrorCategory.NotFound));

        a.IsDeleted = true;
        a.DeletedAt = DateTimeOffset.UtcNow;
        await customers.UpdateCustomerAddressAsync(a, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

public sealed record GetCustomerCatalogListingsQuery(string? Category, string? Search, Guid? CustomerId = null) : IQuery<List<CustomerCatalogListingDto>>;

internal sealed class GetCustomerCatalogListingsQueryHandler(ICustomerRepository customers)
    : IQueryHandler<GetCustomerCatalogListingsQuery, List<CustomerCatalogListingDto>>
{
    public async Task<Result<List<CustomerCatalogListingDto>>> Handle(GetCustomerCatalogListingsQuery request, CancellationToken cancellationToken)
    {
        var list = await customers.GetPublicCatalogListingsAsync(request.Category, request.Search, request.CustomerId, cancellationToken);
        return Result.Success(list);
    }
}

public sealed record GetCustomerRelatedProductsQuery(Guid ProductId, int Limit = 6, Guid? CustomerId = null) : IQuery<List<CustomerCatalogListingDto>>;

internal sealed class GetCustomerRelatedProductsQueryHandler(ICustomerRepository customers)
    : IQueryHandler<GetCustomerRelatedProductsQuery, List<CustomerCatalogListingDto>>
{
    public async Task<Result<List<CustomerCatalogListingDto>>> Handle(GetCustomerRelatedProductsQuery request, CancellationToken cancellationToken)
    {
        var list = await customers.GetRelatedCatalogListingsAsync(request.ProductId, request.Limit, request.CustomerId, cancellationToken);
        return Result.Success(list);
    }
}

public sealed record CartLineRequest(
    Guid ListingId,
    int Quantity,
    int RentalDays,
    string RentalPeriodUnit = "day",
    string OrderType = "rent",
    Guid? ProductVariantId = null,
    Guid? DoctorId = null,
    Guid? HospitalId = null,
    string? ContactNumber = null,
    string? ReferenceNumber = null,
    Guid? RentalPricingPlanId = null,
    DateOnly? RentalStartDate = null,
    bool HasPrescriptionFile = false,
    Guid? PreferredVendorId = null);

public sealed record CustomerGstLineDto(decimal GstPercent, decimal GstAmount);

public sealed record CustomerOrderQuoteDto(
    decimal SubtotalAmount,
    decimal DepositAmount,
    decimal ServiceFeeAmount,
    decimal DistanceFeeAmount,
    decimal ExpressFeeAmount,
    decimal GstAmount,
    decimal TotalAmount,
    List<CustomerBuySuggestionDto> BuySuggestions,
    bool RazorpayTestMode = false,
    bool AblePayTestMode = false,
    List<CustomerGstLineDto>? GstLines = null,
    decimal DiscountAmount = 0,
    string? DiscountCode = null,
    string? DiscountMessage = null,
    string? PublicDiscountCode = null,
    string? PublicDiscountLabel = null);

public sealed record CustomerBuySuggestionDto(
    Guid ListingId,
    string ListingTitle,
    decimal RentAmount,
    decimal BuyAmount,
    decimal SavingsAmount);

public sealed record QuoteCustomerOrdersCommand(
    Guid CustomerId,
    Guid? CustomerAddressId,
    string DeliveryOption,
    IReadOnlyList<CartLineRequest> Lines,
    string? DiscountCode = null) : IQuery<CustomerOrderQuoteDto>;

public sealed record PlaceCustomerOrdersCommand(
    Guid CustomerId,
    Guid? CustomerAddressId,
    string DeliveryOption,
    IReadOnlyList<CartLineRequest> Lines,
    Guid? PlacedByAdminId = null,
    bool AcceptedLegal = false,
    bool AcceptedPrescriptionLegal = false,
    string? SourceSurface = null,
    string? IpAddress = null,
    string? UserAgent = null,
    /// <summary>When true, create draft orders (awaiting_payment) without vendor dispatch offers.</summary>
    bool AwaitPayment = false,
    string? DiscountCode = null) : ICommand<PlaceCustomerOrdersResultDto>;

public sealed class PlaceCustomerOrdersCommandValidator : AbstractValidator<PlaceCustomerOrdersCommand>
{
    public PlaceCustomerOrdersCommandValidator()
    {
        RuleFor(x => x.DeliveryOption).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ListingId).NotEmpty();
            l.RuleFor(x => x.Quantity).GreaterThan(0);
            l.RuleFor(x => x.RentalDays).GreaterThanOrEqualTo(0).LessThanOrEqualTo(366);
            l.RuleFor(x => x.RentalPeriodUnit).Must(RentalPeriod.IsValid)
                .WithMessage("Rental period unit must be day, week, or month.");
            l.RuleFor(x => x.OrderType).NotEmpty().Must(x =>
                string.Equals(x, "rent", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x, "buy", StringComparison.OrdinalIgnoreCase));
        });
    }
}

public sealed record FailedCustomerOrderLineDto(
    Guid ListingId,
    int Quantity,
    int RentalDays,
    string OrderType,
    string ReasonCode,
    string Message,
    IReadOnlyList<VariantStockSuggestionDto>? VariantSuggestions = null,
    string RentalPeriodUnit = "day");

/// <summary>Alternate packaging size (SKU) that has stock, offered when the requested size cannot be fulfilled.</summary>
public sealed record VariantStockSuggestionDto(
    Guid ProductVariantId,
    string Sku,
    decimal SizeValue,
    string SizeUnit,
    decimal BuyPrice,
    int AvailableQuantity);

public sealed record PlaceCustomerOrdersResultDto(
    List<CustomerOrderDto> PlacedOrders,
    List<FailedCustomerOrderLineDto> FailedLines);

public sealed record CustomerOrderDto(
    Guid Id,
    string OrderNumber,
    Guid ListingId,
    string ListingTitle,
    string VendorName,
    Guid VendorId,
    string Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    decimal TotalAmount,
    decimal DepositAmount,
    decimal ServiceFeeAmount,
    decimal DistanceFeeAmount,
    decimal ExpressFeeAmount,
    decimal GstAmount,
    string OrderType,
    int Quantity,
    int RentalDays,
    string RentalPeriodUnit,
    string? ListingPrimaryImageUrl,
    Guid? ProductVariantId = null,
    Guid? DoctorId = null,
    string? DoctorName = null,
    string? DoctorSpecialization = null,
    Guid? HospitalId = null,
    string? HospitalName = null,
    string? HospitalCity = null,
    string? DoctorContactNumber = null,
    string? DoctorUniqueCode = null,
    Guid? RentalPricingPlanId = null,
    string? RentalDurationLabel = null,
    int? RentalDurationDays = null,
    decimal? RentalNormalPrice = null,
    string? RentalDiscountType = null,
    decimal? RentalDiscountValue = null,
    decimal? RentalFinalPrice = null,
    IReadOnlyList<CustomerPrescriptionFileDto>? PrescriptionFiles = null,
    bool IsExtended = false,
    OrderReturnDto? ReturnSettlement = null,
    OrderCancellationRefundDto? CancellationRefund = null,
    string? DiscountCode = null,
    decimal DiscountAmount = 0,
    DateTime CreatedOnUtc = default,
    OrderCancelInfoDto? CancelInfo = null,
    bool PrescriptionRequired = false);

internal static class CustomerOrderPricingRules
{
    public static string NormalizeDeliveryOption(string? option) =>
        string.IsNullOrWhiteSpace(option) ? "standard" : option.Trim().ToLowerInvariant();

    public static string NormalizeOrderType(string? orderType) =>
        string.Equals(orderType?.Trim(), "buy", StringComparison.OrdinalIgnoreCase) ? "buy" : "rent";

    /// <summary>
    /// Unit buy price used for rent-vs-buy comparison (variant price when selected).
    /// </summary>
    public static decimal ResolveUnitBuyPrice(
        VendorProductListingAggregate aggregate,
        CartLineRequest line,
        CustomerPricingOptions options)
    {
        if (line.ProductVariantId.HasValue && line.ProductVariantId.Value != Guid.Empty)
        {
            var variant = aggregate.Variants.FirstOrDefault(v => v.Id == line.ProductVariantId.Value.ToString());
            if (variant != null)
                return variant.BuyPrice;
        }

        return aggregate.BuyPrice ?? (aggregate.DailyRent * options.BuyPriceMultiplierFromDailyRent);
    }

    /// <summary>
    /// When rental subtotal ≥ buy total and buy is enabled, force Buy (customer owns the item).
    /// </summary>
    public static CartLineRequest ApplyRentExceedsBuyRule(
        VendorProductListingAggregate aggregate,
        CartLineRequest line,
        CustomerPricingOptions options,
        out bool convertedToBuy)
    {
        convertedToBuy = false;
        var orderType = NormalizeOrderType(line.OrderType);
        if (orderType != "rent" || !aggregate.IsBuyEnabled)
            return line;

        var rentSubtotal = CalculateLineSubtotal("rent", aggregate, line, options);
        var buyTotal = ResolveUnitBuyPrice(aggregate, line, options) * line.Quantity;
        if (buyTotal <= 0m || rentSubtotal < buyTotal)
            return line;

        convertedToBuy = true;
        return line with
        {
            OrderType = "buy",
            RentalDays = 0,
            RentalPeriodUnit = RentalPeriod.Day,
            RentalPricingPlanId = null,
            RentalStartDate = null
        };
    }

    public static ProductRentalPricingPlanDto? ResolveActiveRentalPlan(
        VendorProductListingAggregate aggregate,
        Guid? rentalPricingPlanId)
    {
        if (!rentalPricingPlanId.HasValue || rentalPricingPlanId.Value == Guid.Empty)
            return null;

        var planId = rentalPricingPlanId.Value.ToString();
        return aggregate.RentalPricingPlans.FirstOrDefault(p =>
            p.IsActive && string.Equals(p.Id, planId, StringComparison.OrdinalIgnoreCase));
    }

    public static decimal ResolveVendorDailyEquivalent(VendorProductListingAggregate aggregate)
    {
        if (aggregate.VendorDailyRent > 0m)
            return aggregate.VendorDailyRent;
        if (aggregate.VendorWeeklyRent > 0m)
            return decimal.Round(aggregate.VendorWeeklyRent / 7m, 4, MidpointRounding.AwayFromZero);
        if (aggregate.VendorMonthlyRent > 0m)
            return decimal.Round(aggregate.VendorMonthlyRent / 30m, 4, MidpointRounding.AwayFromZero);
        return 0m;
    }

    public static bool RequiresAddress(string deliveryOption) =>
        !string.Equals(deliveryOption, "vendor_pickup", StringComparison.OrdinalIgnoreCase);

    public static decimal CalculateExpressFee(string deliveryOption, CustomerPricingOptions options) =>
        string.Equals(deliveryOption, "express", StringComparison.OrdinalIgnoreCase) ? options.ExpressDeliveryFeePerLine : 0m;

    public static decimal CalculateDistanceFee(
        decimal distanceKm,
        CustomerPricingOptions options)
    {
        if (distanceKm <= options.FreeDistanceKm)
            return 0m;

        var extra = distanceKm - options.FreeDistanceKm;
        if (extra <= 0m)
            return 0m;

        var extraKm = Math.Ceiling((double)extra);
        return decimal.Round((decimal)extraKm * options.DistanceFeePerKm, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateGst(decimal taxableAmount, decimal? gstPercent, CustomerPricingOptions options)
    {
        var effectiveGst = gstPercent ?? options.GstPercent;
        if (taxableAmount <= 0 || effectiveGst <= 0)
            return 0m;

        return decimal.Round((taxableAmount * effectiveGst) / 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateLineSubtotal(
        string orderType,
        VendorProductListingAggregate aggregate,
        CartLineRequest line,
        CustomerPricingOptions options)
    {
        if (line.ProductVariantId.HasValue && line.ProductVariantId.Value != Guid.Empty)
        {
            var variant = aggregate.Variants.FirstOrDefault(v => v.Id == line.ProductVariantId.Value.ToString());
            if (variant != null)
            {
                if (string.Equals(orderType, "buy", StringComparison.OrdinalIgnoreCase))
                {
                    return variant.BuyPrice * line.Quantity;
                }
                return variant.BuyPrice * line.RentalDays * line.Quantity;
            }
        }

        if (string.Equals(orderType, "buy", StringComparison.OrdinalIgnoreCase))
        {
            var unitBuyPrice = aggregate.BuyPrice ?? (aggregate.DailyRent * options.BuyPriceMultiplierFromDailyRent);
            return unitBuyPrice * line.Quantity;
        }

        var plan = ResolveActiveRentalPlan(aggregate, line.RentalPricingPlanId);
        if (plan is not null)
        {
            return plan.FinalRentalPrice * line.Quantity;
        }

        var customerRate = RentalPeriod.SelectCustomerRate(
            line.RentalPeriodUnit, aggregate.DailyRent, aggregate.WeeklyRent, aggregate.MonthlyRent);
        return customerRate * line.RentalDays * line.Quantity;
    }

    public static decimal CalculateVendorLineSubtotal(
        string orderType,
        VendorProductListingAggregate aggregate,
        CartLineRequest line,
        CustomerPricingOptions options)
    {
        if (line.ProductVariantId.HasValue && line.ProductVariantId.Value != Guid.Empty)
        {
            var variant = aggregate.Variants.FirstOrDefault(v => v.Id == line.ProductVariantId.Value.ToString());
            if (variant != null)
            {
                if (string.Equals(orderType, "buy", StringComparison.OrdinalIgnoreCase))
                {
                    return variant.VendorPrice * line.Quantity;
                }
                return variant.VendorPrice * line.RentalDays * line.Quantity;
            }
        }

        if (string.Equals(orderType, "buy", StringComparison.OrdinalIgnoreCase))
        {
            var unitVendorBuyPrice = aggregate.VendorBuyPrice ?? (aggregate.VendorDailyRent * options.BuyPriceMultiplierFromDailyRent);
            return unitVendorBuyPrice * line.Quantity;
        }

        var plan = ResolveActiveRentalPlan(aggregate, line.RentalPricingPlanId);
        if (plan is not null)
        {
            return ResolveVendorDailyEquivalent(aggregate) * plan.DurationDays * line.Quantity;
        }

        var vendorRate = RentalPeriod.SelectVendorRate(
            line.RentalPeriodUnit, aggregate.VendorDailyRent, aggregate.VendorWeeklyRent, aggregate.VendorMonthlyRent);
        return vendorRate * line.RentalDays * line.Quantity;
    }

    public static decimal CalculateDistanceKm(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        const double earthRadiusKm = 6371d;
        static double ToRadians(decimal angle) => (double)angle * Math.PI / 180d;

        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a =
            Math.Sin(dLat / 2d) * Math.Sin(dLat / 2d) +
            Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
            Math.Sin(dLon / 2d) * Math.Sin(dLon / 2d);
        a = Math.Max(0d, Math.Min(1d, a));
        var c = 2d * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1d - a));
        return decimal.Round((decimal)(earthRadiusKm * c), 2, MidpointRounding.AwayFromZero);
    }

    public static DeliveryDistanceResult ResolveDeliveryDistance(
        decimal customerLat,
        decimal customerLng,
        VendorProductListingAggregate aggregate,
        List<VendorServiceArea> vendorServiceAreas,
        CustomerPricingOptions options,
        bool enforceServiceRadius = true)
    {
        var enforce = enforceServiceRadius && options.EnforceVendorServiceRadius;
        var activeAreas = vendorServiceAreas
            .Where(a => a.IsActive && !a.IsDeleted)
            .ToList();

        if (activeAreas.Count > 0)
        {
            var areaDistances = activeAreas
                .Select(area =>
                {
                    var distanceKm = CalculateDistanceKm(
                        customerLat,
                        customerLng,
                        area.CenterLatitude,
                        area.CenterLongitude);
                    return new { distanceKm, area.ServiceRadiusKm };
                })
                .ToList();

            var withinAreaDistances = areaDistances
                .Where(x => !enforce || x.distanceKm <= x.ServiceRadiusKm)
                .Select(x => x.distanceKm)
                .OrderBy(x => x)
                .ToList();

            if (withinAreaDistances.Count > 0)
            {
                return DeliveryDistanceResult.Success(withinAreaDistances[0]);
            }

            if (enforce)
            {
                return DeliveryDistanceResult.Fail(
                    "customers.out_of_service_area",
                    "This delivery address is outside the vendor's service area. Please choose another address, or remove items that cannot be delivered there.");
            }

            return DeliveryDistanceResult.Success(areaDistances.Min(x => x.distanceKm));
        }

        if (aggregate.VendorLatitude.HasValue && aggregate.VendorLongitude.HasValue)
        {
            var distanceKm = CalculateDistanceKm(
                customerLat,
                customerLng,
                aggregate.VendorLatitude.Value,
                aggregate.VendorLongitude.Value);

            if (enforce && distanceKm > options.DefaultServiceRadiusKm)
            {
                return DeliveryDistanceResult.Fail(
                    "customers.out_of_service_area",
                    "This delivery address is outside the vendor's service area. Please choose another address, or remove items that cannot be delivered there.");
            }

            return DeliveryDistanceResult.Success(distanceKm);
        }

        return DeliveryDistanceResult.Fail(
            "customers.vendor_location_missing",
            "This item cannot be delivered yet because the vendor's location is not set up. Please try another product.");
    }
}

internal sealed record DeliveryDistanceResult(bool IsSuccess, decimal DistanceKm, string? ErrorCode, string? ErrorMessage)
{
    public static DeliveryDistanceResult Success(decimal distanceKm) => new(true, distanceKm, null, null);
    public static DeliveryDistanceResult Fail(string errorCode, string errorMessage) => new(false, 0m, errorCode, errorMessage);
}

internal sealed class QuoteCustomerOrdersCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IDiscountCodeRepository discountCodes,
    IOptions<CustomerPricingOptions> pricingOptions,
    IOptions<RazorpayOptions> razorpayOptions,
    IAblePayPaymentService ablePay)
    : IQueryHandler<QuoteCustomerOrdersCommand, CustomerOrderQuoteDto>
{
    public async Task<Result<CustomerOrderQuoteDto>> Handle(QuoteCustomerOrdersCommand request, CancellationToken cancellationToken)
    {
        var customer = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || customer.IsDeleted)
            return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        var deliveryOption = CustomerOrderPricingRules.NormalizeDeliveryOption(request.DeliveryOption);
        CustomerAddress? address = null;
        if (request.CustomerAddressId is { } aid)
        {
            address = await customers.GetCustomerAddressByIdAsync(request.CustomerId, aid, cancellationToken);
            if (address is null)
                return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.address_not_found", "Address not found.", ErrorCategory.Validation));
        }
        else if (CustomerOrderPricingRules.RequiresAddress(deliveryOption))
        {
            return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.address_required", "Please select a delivery address.", ErrorCategory.Validation));
        }

        if (CustomerOrderPricingRules.RequiresAddress(deliveryOption) &&
            (!address?.Latitude.HasValue ?? true || !address.Longitude.HasValue))
        {
            return Result.Failure<CustomerOrderQuoteDto>(new Error(
                "customers.address_pin_required",
                "Selected address is missing a map pin. Please edit the address and place the pin on the map.",
                ErrorCategory.Validation));
        }

        var options = pricingOptions.Value;
        var pricedLines = new List<CheckoutPriceLine>();
        var buySuggestions = new List<CustomerBuySuggestionDto>();
        var vendorAreasByVendorId = new Dictionary<Guid, List<VendorServiceArea>>();

        foreach (var line in request.Lines)
        {
            var orderType = CustomerOrderPricingRules.NormalizeOrderType(line.OrderType);
            if (orderType == "rent"
                && line.RentalDays <= 0
                && (!line.RentalPricingPlanId.HasValue || line.RentalPricingPlanId.Value == Guid.Empty))
            {
                return Result.Failure<CustomerOrderQuoteDto>(new Error(
                    "customers.rental_days_required",
                    "Rental days must be greater than zero for rent orders.",
                    ErrorCategory.Validation));
            }

            var agg = await customers.GetListingForCustomerAsync(line.ListingId, cancellationToken);
            if (agg is null)
                return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.listing_not_found", "Listing not found.", ErrorCategory.NotFound));

            if (orderType == "rent"
                && line.RentalPricingPlanId.HasValue
                && line.RentalPricingPlanId.Value != Guid.Empty
                && CustomerOrderPricingRules.ResolveActiveRentalPlan(agg, line.RentalPricingPlanId) is null)
            {
                return Result.Failure<CustomerOrderQuoteDto>(new Error(
                    "customers.rental_plan_not_found",
                    $"Selected rental pricing plan is not available for \"{agg.ListingTitle}\".",
                    ErrorCategory.Validation));
            }

            if (orderType == "buy" && !agg.IsBuyEnabled)
            {
                return Result.Failure<CustomerOrderQuoteDto>(new Error(
                    "customers.buy_not_enabled",
                    $"Buy is not enabled for \"{agg.ListingTitle}\".",
                    ErrorCategory.Validation));
            }
            if (orderType == "rent" && !agg.IsRentEnabled)
            {
                return Result.Failure<CustomerOrderQuoteDto>(new Error(
                    "customers.rent_not_enabled",
                    $"Rent is not enabled for \"{agg.ListingTitle}\".",
                    ErrorCategory.Validation));
            }

            if (!CustomerCatalogListingStatus.IsVisibleOnPublicCatalog(agg.ListingStatus))
                return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.listing_unavailable", "Listing is not available.", ErrorCategory.Validation));

            if (!string.Equals(agg.VendorAccountStatus, "active", StringComparison.OrdinalIgnoreCase))
                return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.vendor_inactive", "Vendor is not accepting rentals.", ErrorCategory.Validation));

            var trackedListing = await vendors.GetVendorProductListingByIdAsync(agg.VendorId, agg.ListingId, cancellationToken);
            if (trackedListing is null)
                return Result.Failure<CustomerOrderQuoteDto>(new Error("customers.listing_not_found", "Listing not found.", ErrorCategory.NotFound));

            var held = await customers.SumOpenOrderQuantityAsync(trackedListing.Id, line.ProductVariantId, cancellationToken);
            var listingInventory = await vendors.GetVendorInventoryByListingIdAsync(trackedListing.Id, cancellationToken);
            if (line.ProductVariantId.HasValue)
            {
                var varAvailable = CustomerMarketplaceStock.ResolveAvailable(agg, line.ProductVariantId);
                if (varAvailable - held < line.Quantity)
                    return Result.Failure<CustomerOrderQuoteDto>(new Error(
                        "customers.insufficient_stock",
                        $"Not enough availability for \"{trackedListing.ListingTitle}\" ({CustomerMarketplaceStock.SizeOrSkuLabel(agg, line.ProductVariantId)}).",
                        ErrorCategory.Validation));
            }
            else
            {
                var listingAvailable = listingInventory?.AvailableQuantity ?? trackedListing.AvailableQuantity;
                var available = Math.Min(
                    CustomerMarketplaceStock.ResolveAvailable(agg, null),
                    Math.Max(0, listingAvailable));
                if (available - held < line.Quantity)
                    return Result.Failure<CustomerOrderQuoteDto>(new Error(
                        "customers.insufficient_stock",
                        $"Not enough availability for \"{trackedListing.ListingTitle}\".",
                        ErrorCategory.Validation));
            }

            var depositPerUnit = agg.CategoryDepositRequired ? agg.SecurityDeposit : 0m;
            var lineSubtotal = CustomerOrderPricingRules.CalculateLineSubtotal(orderType, agg, line, options);
            // Only suggest Buy when the product actually offers it (admin Buy enabled).
            if (orderType == "rent" && agg.IsBuyEnabled)
            {
                var equivalentBuyAmount = decimal.Round(
                    CustomerOrderPricingRules.ResolveUnitBuyPrice(agg, line, options) * line.Quantity,
                    2,
                    MidpointRounding.AwayFromZero);
                if (equivalentBuyAmount > 0 && lineSubtotal >= equivalentBuyAmount)
                {
                    buySuggestions.Add(new CustomerBuySuggestionDto(
                        agg.ListingId,
                        trackedListing.ListingTitle,
                        decimal.Round(lineSubtotal, 2, MidpointRounding.AwayFromZero),
                        equivalentBuyAmount,
                        decimal.Round(Math.Max(0, lineSubtotal - equivalentBuyAmount), 2, MidpointRounding.AwayFromZero)));
                }
            }
            var lineDeposit = orderType == "buy" ? 0m : depositPerUnit * line.Quantity;
            var lineExpressFee = CustomerOrderPricingRules.CalculateExpressFee(deliveryOption, options);
            decimal lineDistanceFee = 0m;

            if (CustomerOrderPricingRules.RequiresAddress(deliveryOption))
            {
                if (!vendorAreasByVendorId.TryGetValue(agg.VendorId, out var vendorAreas))
                {
                    vendorAreas = await vendors.GetVendorServiceAreasAsync(agg.VendorId, cancellationToken);
                    vendorAreasByVendorId[agg.VendorId] = vendorAreas;
                }

                var distanceResult = CustomerOrderPricingRules.ResolveDeliveryDistance(
                    address!.Latitude!.Value,
                    address.Longitude!.Value,
                    agg,
                    vendorAreas,
                    options);
                if (!distanceResult.IsSuccess)
                {
                    return Result.Failure<CustomerOrderQuoteDto>(new Error(
                        distanceResult.ErrorCode ?? "customers.delivery_distance_error",
                        distanceResult.ErrorMessage ?? "Unable to validate delivery distance.",
                        ErrorCategory.Validation));
                }

                lineDistanceFee = CustomerOrderPricingRules.CalculateDistanceFee(distanceResult.DistanceKm, options);
            }
            var lineServiceFee = options.BaseServiceFeePerLine + lineExpressFee + lineDistanceFee;
            pricedLines.Add(new CheckoutPriceLine(
                lineSubtotal,
                lineDeposit,
                lineServiceFee,
                lineDistanceFee,
                lineExpressFee,
                agg.GstPercent,
                orderType,
                agg.ProductId,
                agg.CategoryId));
        }

        var decision = await CheckoutDiscountResolver.ResolveAsync(
            discountCodes,
            request.CustomerId,
            request.DiscountCode,
            pricedLines.Select(line => new DiscountLineInput(line.ItemSubtotal, line.OrderType, line.ProductId, line.CategoryId)).ToList(),
            cancellationToken);

        decimal subtotalAmount = 0m;
        decimal depositAmount = 0m;
        decimal serviceFeeAmount = 0m;
        decimal distanceFeeAmount = 0m;
        decimal expressFeeAmount = 0m;
        decimal gstAmount = 0m;
        var gstByRate = new Dictionary<decimal, decimal>();
        for (var i = 0; i < pricedLines.Count; i++)
        {
            var line = pricedLines[i];
            var share = i < decision.LineDiscounts.Count ? decision.LineDiscounts[i] : 0m;
            var lineGst = CustomerOrderPricingRules.CalculateGst(line.ItemSubtotal - share + line.ServiceFee, line.GstPercent, options);
            subtotalAmount += line.ItemSubtotal;
            depositAmount += line.Deposit;
            serviceFeeAmount += line.ServiceFee;
            distanceFeeAmount += line.DistanceFee;
            expressFeeAmount += line.ExpressFee;
            gstAmount += lineGst;
            if (lineGst > 0m)
            {
                gstByRate.TryGetValue(line.GstPercent, out var bucket);
                gstByRate[line.GstPercent] = bucket + lineGst;
            }
        }

        var gstLines = gstByRate
            .OrderBy(x => x.Key)
            .Select(x => new CustomerGstLineDto(x.Key, decimal.Round(x.Value, 2, MidpointRounding.AwayFromZero)))
            .ToList();
        var discountAmount = decision.Applied ? decision.TotalDiscount : 0m;

        return Result.Success(new CustomerOrderQuoteDto(
            decimal.Round(subtotalAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(depositAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(serviceFeeAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(distanceFeeAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(expressFeeAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(gstAmount, 2, MidpointRounding.AwayFromZero),
            decimal.Round(subtotalAmount - discountAmount + depositAmount + serviceFeeAmount + gstAmount, 2, MidpointRounding.AwayFromZero),
            buySuggestions,
            !ablePay.IsConfigured && razorpayOptions.Value.KeyId.Trim().StartsWith("rzp_test_", StringComparison.OrdinalIgnoreCase),
            ablePay.IsConfigured && string.Equals(ablePay.Mode, "TEST", StringComparison.OrdinalIgnoreCase),
            gstLines,
            discountAmount,
            decision.Applied ? decision.Code : null,
            decision.Message,
            decision.PublicCode,
            decision.PublicLabel));
    }
}

file sealed record PendingCheckoutPlacement(
    CustomerRentalOrder Order,
    VendorProductListingAggregate Aggregate,
    string ListingTitle,
    string PlacementTitle,
    string OrderType,
    CartLineRequest SourceLine,
    decimal ItemSubtotal,
    decimal Fees);

file sealed record CheckoutPriceLine(
    decimal ItemSubtotal,
    decimal Deposit,
    decimal ServiceFee,
    decimal DistanceFee,
    decimal ExpressFee,
    decimal GstPercent,
    string OrderType,
    Guid ProductId,
    Guid CategoryId);

internal sealed class PlaceCustomerOrdersCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IDiscountCodeRepository discountCodes,
    IOptions<CustomerPricingOptions> pricingOptions,
    CustomerSmsNotifier customerSms,
    ILegalAcceptanceRecorder legalAcceptances,
    ISequentialDispatchService dispatch)
    : ICommandHandler<PlaceCustomerOrdersCommand, PlaceCustomerOrdersResultDto>
{
    public async Task<Result<PlaceCustomerOrdersResultDto>> Handle(PlaceCustomerOrdersCommand request, CancellationToken cancellationToken)
    {
        var customer = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || customer.IsDeleted)
            return Result.Failure<PlaceCustomerOrdersResultDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        if (request.PlacedByAdminId is null)
        {
            var checkoutGate = await legalAcceptances.BuildScreenAcceptancesAsync(
                LegalCatalog.ActorTypes.Customer,
                request.CustomerId,
                request.SourceSurface,
                LegalCatalog.Screens.Checkout,
                request.AcceptedLegal,
                null,
                request.IpAddress,
                request.UserAgent,
                null,
                cancellationToken);
            if (!checkoutGate.IsSuccess)
                return Result.Failure<PlaceCustomerOrdersResultDto>(checkoutGate.Errors);

            var needsPrescription = request.Lines.Any(l =>
                l.DoctorId.HasValue
                || l.HasPrescriptionFile
                || !string.IsNullOrWhiteSpace(l.ReferenceNumber));
            IReadOnlyList<LegalAcceptance> prescriptionRows = [];
            if (needsPrescription)
            {
                var rxGate = await legalAcceptances.BuildScreenAcceptancesAsync(
                    LegalCatalog.ActorTypes.Customer,
                    request.CustomerId,
                    request.SourceSurface,
                    LegalCatalog.Screens.Prescription,
                    request.AcceptedPrescriptionLegal,
                    null,
                    request.IpAddress,
                    request.UserAgent,
                    null,
                    cancellationToken);
                if (!rxGate.IsSuccess)
                    return Result.Failure<PlaceCustomerOrdersResultDto>(rxGate.Errors);
                prescriptionRows = rxGate.Value;
            }

            try
            {
                await legalAcceptances.SaveAcceptancesAsync(prescriptionRows, cancellationToken);
                await legalAcceptances.SaveAcceptancesAsync(checkoutGate.Value, cancellationToken);
            }
            catch
            {
                return Result.Failure<PlaceCustomerOrdersResultDto>(new Error(
                    "legal.acceptance_save_failed",
                    "Could not record policy acceptance. Please try again.",
                    ErrorCategory.Validation));
            }
        }

        var deliveryOption = CustomerOrderPricingRules.NormalizeDeliveryOption(request.DeliveryOption);
        CustomerAddress? address = null;
        if (request.CustomerAddressId is { } aid)
        {
            address = await customers.GetCustomerAddressByIdAsync(request.CustomerId, aid, cancellationToken);
            if (address is null)
                return Result.Failure<PlaceCustomerOrdersResultDto>(new Error("customers.address_not_found", "Address not found.", ErrorCategory.Validation));
        }
        else if (CustomerOrderPricingRules.RequiresAddress(deliveryOption))
        {
            return Result.Failure<PlaceCustomerOrdersResultDto>(new Error("customers.address_required", "Please select a delivery address.", ErrorCategory.Validation));
        }

        if (CustomerOrderPricingRules.RequiresAddress(deliveryOption) &&
            (!address?.Latitude.HasValue ?? true || !address.Longitude.HasValue))
        {
            return Result.Failure<PlaceCustomerOrdersResultDto>(new Error(
                "customers.address_pin_required",
                "Selected address is missing a map pin. Please edit the address and place the pin on the map.",
                ErrorCategory.Validation));
        }

        var options = pricingOptions.Value;
        var placed = new List<CustomerOrderDto>();
        var failed = new List<FailedCustomerOrderLineDto>();
        var pendingPlacements = new List<PendingCheckoutPlacement>();
        var vendorAreasByVendorId = new Dictionary<Guid, List<VendorServiceArea>>();
        var baseOrderNumber = await GenerateUniqueOrderNumber(customers, cancellationToken);
        var lineIndex = 0;

        // NOTE: remaining body unchanged — marker for PlacedByAdminId already set on order entity below
        // We keep the original method body by not duplicating; only the order creation site was patched.

        foreach (var line in request.Lines)
        {
            var agg = await customers.GetListingForCustomerAsync(line.ListingId, cancellationToken);
            if (agg is null)
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    CustomerOrderPricingRules.NormalizeOrderType(line.OrderType),
                    "customers.listing_not_found",
                    "Listing not found."));
                continue;
            }

            var effectiveLine = CustomerOrderPricingRules.ApplyRentExceedsBuyRule(agg, line, options, out _);
            var orderType = CustomerOrderPricingRules.NormalizeOrderType(effectiveLine.OrderType);
            ProductRentalPricingPlanDto? selectedPlan = null;
            if (orderType == "rent"
                && effectiveLine.RentalPricingPlanId.HasValue
                && effectiveLine.RentalPricingPlanId.Value != Guid.Empty)
            {
                selectedPlan = CustomerOrderPricingRules.ResolveActiveRentalPlan(agg, effectiveLine.RentalPricingPlanId);
                if (selectedPlan is null)
                {
                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        "customers.rental_plan_not_found",
                        "Selected rental pricing plan is not available."));
                    continue;
                }
            }

            if (orderType == "rent" && effectiveLine.RentalDays <= 0 && selectedPlan is null)
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.rental_days_required",
                    "Rental days must be greater than zero for rent orders."));
                continue;
            }

            // Rent-only (Buy disabled): allow rent even when rental cost ≥ buy price reference.
            // ApplyRentExceedsBuyRule already skips conversion when !IsBuyEnabled.

            if (orderType == "buy" && !agg.IsBuyEnabled)
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.buy_not_enabled",
                    $"Buy is not enabled for \"{agg.ListingTitle}\"."));
                continue;
            }
            if (orderType == "rent" && !agg.IsRentEnabled)
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.rent_not_enabled",
                    $"Rent is not enabled for \"{agg.ListingTitle}\"."));
                continue;
            }

            if (!CustomerCatalogListingStatus.IsVisibleOnPublicCatalog(agg.ListingStatus))
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.listing_unavailable",
                    "Listing is not available."));
                continue;
            }

            if (!string.Equals(agg.VendorAccountStatus, "active", StringComparison.OrdinalIgnoreCase))
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.vendor_inactive",
                    "Vendor is not accepting orders."));
                continue;
            }

            var trackedListing = await vendors.GetVendorProductListingByIdAsync(agg.VendorId, agg.ListingId, cancellationToken);
            if (trackedListing is null)
            {
                failed.Add(new FailedCustomerOrderLineDto(
                    line.ListingId,
                    line.Quantity,
                    line.RentalDays,
                    orderType,
                    "customers.listing_not_found",
                    "Listing not found."));
                continue;
            }

            var held = await customers.SumOpenOrderQuantityAsync(trackedListing.Id, line.ProductVariantId, cancellationToken);
            var listingInventory = await vendors.GetVendorInventoryByListingIdAsync(trackedListing.Id, cancellationToken);
            if (line.ProductVariantId.HasValue)
            {
                var varAvailable = CustomerMarketplaceStock.ResolveAvailable(agg, line.ProductVariantId);
                if (varAvailable - held < line.Quantity)
                {
                    var suggestions = BuildVariantSuggestions(agg, line.ProductVariantId.Value);
                    var suggestionHint = suggestions.Count > 0
                        ? " Other sizes are in stock — see suggestions."
                        : string.Empty;
                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        "customers.insufficient_stock",
                        $"Not enough availability for \"{trackedListing.ListingTitle}\" ({CustomerMarketplaceStock.SizeOrSkuLabel(agg, line.ProductVariantId)}).{suggestionHint}",
                        suggestions));
                    continue;
                }
            }
            else
            {
                var listingAvailable = listingInventory?.AvailableQuantity ?? trackedListing.AvailableQuantity;
                var available = Math.Min(
                    CustomerMarketplaceStock.ResolveAvailable(agg, null),
                    Math.Max(0, listingAvailable));
                if (available - held < line.Quantity)
                {
                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        "customers.insufficient_stock",
                        $"Not enough availability for \"{trackedListing.ListingTitle}\"."));
                    continue;
                }
            }

            // Doctor reference is optional (Admin-curated Unique ID lookup on customer side later).
            // Do not block place-order when category has prescription_required.

            var depositPerUnit = agg.CategoryDepositRequired ? agg.SecurityDeposit : 0m;
            var subtotal = CustomerOrderPricingRules.CalculateLineSubtotal(orderType, agg, effectiveLine, options);
            var vendorSubtotal = CustomerOrderPricingRules.CalculateVendorLineSubtotal(orderType, agg, effectiveLine, options);
            var deposit = orderType == "buy" ? 0m : depositPerUnit * effectiveLine.Quantity;
            var expressFee = CustomerOrderPricingRules.CalculateExpressFee(deliveryOption, options);

            decimal distanceFee = 0m;
            if (CustomerOrderPricingRules.RequiresAddress(deliveryOption))
            {
                if (!vendorAreasByVendorId.TryGetValue(agg.VendorId, out var vendorAreas))
                {
                    vendorAreas = await vendors.GetVendorServiceAreasAsync(agg.VendorId, cancellationToken);
                    vendorAreasByVendorId[agg.VendorId] = vendorAreas;
                }

                var distanceResult = CustomerOrderPricingRules.ResolveDeliveryDistance(
                    address!.Latitude!.Value,
                    address.Longitude!.Value,
                    agg,
                    vendorAreas,
                    options,
                    enforceServiceRadius: request.PlacedByAdminId is null);
                if (!distanceResult.IsSuccess)
                {
                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        distanceResult.ErrorCode ?? "customers.delivery_distance_error",
                        distanceResult.ErrorMessage ?? "Unable to validate delivery distance."));
                    continue;
                }

                distanceFee = CustomerOrderPricingRules.CalculateDistanceFee(distanceResult.DistanceKm, options);
            }

            var fees = options.BaseServiceFeePerLine + expressFee + distanceFee;
            var gstAmount = CustomerOrderPricingRules.CalculateGst(subtotal + fees, agg.GstPercent, options);
            var total = subtotal + deposit + fees + gstAmount;

            var orderNumber = $"{baseOrderNumber}-{lineIndex + 1:D2}";
            lineIndex++;
            // Provisional dates only — final Start/End are set when vendor marks Active (delivery day).
            var start = DateOnly.FromDateTime(DateTime.UtcNow.Date);
            string periodUnit;
            int rentalDays;
            DateOnly end;
            if (orderType == "buy")
            {
                periodUnit = RentalPeriod.Day;
                rentalDays = 0;
                end = start;
            }
            else if (selectedPlan is not null)
            {
                periodUnit = RentalPeriod.Day;
                rentalDays = selectedPlan.DurationDays;
                end = start.AddDays(selectedPlan.DurationDays);
            }
            else
            {
                periodUnit = RentalPeriod.Normalize(effectiveLine.RentalPeriodUnit);
                rentalDays = effectiveLine.RentalDays;
                end = RentalPeriod.AddPeriods(start, periodUnit, rentalDays);
            }

            var order = new CustomerRentalOrder
            {
                OrderNumber = orderNumber,
                CustomerId = request.CustomerId,
                VendorProductListingId = agg.ListingId,
                CustomerAddressId = request.CustomerAddressId,
                Quantity = effectiveLine.Quantity,
                RentalDays = rentalDays,
                RentalPeriodUnit = periodUnit,
                OrderType = orderType,
                DeliveryOption = deliveryOption,
                Status = request.AwaitPayment ? "awaiting_payment" : "awaiting_vendor_acceptance",
                SubtotalAmount = subtotal,
                VendorSubtotalAmount = vendorSubtotal,
                DepositAmount = deposit,
                ServiceFeeAmount = fees,
                DistanceFeeAmount = distanceFee,
                ExpressFeeAmount = expressFee,
                GstAmount = gstAmount,
                TotalAmount = total,
                StartDate = start,
                EndDate = end,
                ProductVariantId = effectiveLine.ProductVariantId,
                RentalPricingPlanId = selectedPlan is not null && Guid.TryParse(selectedPlan.Id, out var planGuid)
                    ? planGuid
                    : null,
                RentalDurationLabel = selectedPlan?.DurationLabel,
                RentalDurationDays = selectedPlan?.DurationDays,
                RentalNormalPrice = selectedPlan?.NormalPrice,
                RentalDiscountType = selectedPlan?.DiscountType,
                RentalDiscountValue = selectedPlan?.DiscountValue,
                RentalFinalPrice = selectedPlan?.FinalRentalPrice,
                PlacedByAdminId = request.PlacedByAdminId,
                PreferredVendorId = request.PlacedByAdminId.HasValue ? effectiveLine.PreferredVendorId : null,
            };

            if (effectiveLine.DoctorId.HasValue)
            {
                var doctor = await customers.GetDoctorByIdAsync(effectiveLine.DoctorId.Value, cancellationToken);
                if (doctor is null || !doctor.IsActive)
                {
                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        "customers.doctor_not_found",
                        "Doctor reference was not found or is inactive."));
                    continue;
                }

                order.DoctorReference = new CustomerOrderDoctorReference
                {
                    DoctorId = doctor.Id,
                };
            }

            var placementTitle = trackedListing.ListingTitle;
            if (order.ProductVariantId.HasValue && agg.Variants != null)
            {
                var variant = agg.Variants.FirstOrDefault(v => string.Equals(v.Id, order.ProductVariantId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
                if (variant != null)
                {
                    placementTitle += $" ({Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit)})";
                }
            }

            pendingPlacements.Add(new PendingCheckoutPlacement(
                order,
                agg,
                trackedListing.ListingTitle,
                placementTitle,
                orderType,
                line,
                subtotal,
                fees));
        }

        if (pendingPlacements.Count > 0 && !string.IsNullOrWhiteSpace(request.DiscountCode))
        {
            var decision = await CheckoutDiscountResolver.ResolveAsync(
                discountCodes,
                request.CustomerId,
                request.DiscountCode,
                pendingPlacements.Select(row => new DiscountLineInput(
                    row.ItemSubtotal,
                    row.Order.OrderType,
                    row.Aggregate.ProductId,
                    row.Aggregate.CategoryId)).ToList(),
                cancellationToken);
            if (!decision.Applied)
            {
                return Result.Failure<PlaceCustomerOrdersResultDto>(new Error(
                    "customers.discount_invalid",
                    decision.Message ?? DiscountCodeEngine.InvalidMessage,
                    ErrorCategory.Validation));
            }

            for (var i = 0; i < pendingPlacements.Count; i++)
            {
                var row = pendingPlacements[i];
                var share = i < decision.LineDiscounts.Count ? decision.LineDiscounts[i] : 0m;
                row.Order.DiscountAmount = share;
                if (share > 0m)
                {
                    row.Order.DiscountCode = decision.Code;
                    row.Order.DiscountCodeId = decision.CodeId;
                }

                row.Order.GstAmount = CustomerOrderPricingRules.CalculateGst(
                    row.ItemSubtotal - share + row.Fees,
                    row.Aggregate.GstPercent,
                    options);
                row.Order.TotalAmount = row.ItemSubtotal - share + row.Order.DepositAmount + row.Fees + row.Order.GstAmount;
            }
        }

        foreach (var pending in pendingPlacements)
        {
            var order = pending.Order;
            var agg = pending.Aggregate;
            var orderType = pending.OrderType;
            var line = pending.SourceLine;
            var placementTitle = pending.PlacementTitle;

            await customers.AddCustomerRentalOrderAsync(order, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);

            if (request.AwaitPayment)
            {
                // Checkout opens the payment window immediately, so a "Payment due" alert would only be noise
                // (and wrong if the window is closed). It is useful only for admin payment links paid later.
                if (string.Equals(request.SourceSurface, CheckoutSessionSources.AdminPaymentLink, StringComparison.OrdinalIgnoreCase))
                    await customers.AddCustomerNotificationAsync(
                    new CustomerNotification
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = request.CustomerId,
                        Title = $"Order {order.OrderNumber} awaiting payment",
                        Body = $"Complete payment to submit your {orderType} request for \"{pending.ListingTitle}\".",
                        NotificationType = "order_awaiting_payment",
                        RelatedOrderId = order.Id,
                    },
                    cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var started = await dispatch.StartWaveAsync(
                    order,
                    agg.ProductId,
                    excludeVendorIds: [],
                    listingTitle: placementTitle,
                    cancellationToken);
                await dispatch.PersistAsync(cancellationToken);

                if (!started)
                {
                    order.Status = "dispatch_failed";
                    await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
                    await OrderCancellationRefunds.TryOpenAsync(
                        customers,
                        order,
                        CancellationOutcomes.DispatchFailed,
                        CancellationActors.System,
                        null,
                        cancellationToken);
                    await customers.SaveChangesAsync(cancellationToken);

                    failed.Add(new FailedCustomerOrderLineDto(
                        line.ListingId,
                        line.Quantity,
                        line.RentalDays,
                        orderType,
                        "customers.dispatch_no_vendor",
                        "No eligible vendor available right now."));
                    continue;
                }

                await customers.AddCustomerNotificationAsync(
                    new CustomerNotification
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = request.CustomerId,
                        Title = $"Order {order.OrderNumber} submitted",
                        Body = $"Your {orderType} request for \"{pending.ListingTitle}\" is awaiting vendor acceptance.",
                        NotificationType = "order_pending",
                        RelatedOrderId = order.Id,
                    },
                    cancellationToken);
                await customerSms.TrySendAsync(
                    request.CustomerId,
                    SmsTemplates.CustomerOrderPending(order.OrderNumber),
                    CustomerSmsKind.OrderPlaced,
                    cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
            }

            var vendorDisplay = string.IsNullOrWhiteSpace(agg.VendorBusinessName) ? "Vendor" : agg.VendorBusinessName!;
            var primaryImg = agg.ImageUrls.Count > 0 ? agg.ImageUrls[0] : null;
            placed.Add(new CustomerOrderDto(
                order.Id,
                order.OrderNumber,
                order.VendorProductListingId,
                placementTitle,
                vendorDisplay,
                agg.VendorId,
                CustomerOrderStatusMapper.ToDisplay(order.Status),
                order.StartDate,
                order.EndDate,
                order.TotalAmount,
                order.DepositAmount,
                order.ServiceFeeAmount,
                order.DistanceFeeAmount,
                order.ExpressFeeAmount,
                order.GstAmount,
                order.OrderType,
                order.Quantity,
                order.RentalDays,
                order.RentalPeriodUnit,
                primaryImg,
                ProductVariantId: order.ProductVariantId,
                DoctorId: order.DoctorReference?.DoctorId,
                HospitalId: null,
                RentalPricingPlanId: order.RentalPricingPlanId,
                RentalDurationLabel: order.RentalDurationLabel,
                RentalDurationDays: order.RentalDurationDays,
                RentalNormalPrice: order.RentalNormalPrice,
                RentalDiscountType: order.RentalDiscountType,
                RentalDiscountValue: order.RentalDiscountValue,
                RentalFinalPrice: order.RentalFinalPrice,
                IsExtended: order.IsExtended,
                DiscountCode: order.DiscountCode,
                DiscountAmount: order.DiscountAmount));
        }

        if (request.PlacedByAdminId is Guid adminId && placed.Count > 0)
        {
            await vendors.AddAdminAuditLogAsync(new Domain.Vendors.AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminId = adminId,
                ActionType = "CUSTOMER_ORDER_PLACED_BY_ADMIN",
                EntityType = "Customer",
                EntityId = request.CustomerId,
                Notes = $"Placed {placed.Count} order(s); failed={failed.Count}"
            }, cancellationToken);
            await vendors.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(new PlaceCustomerOrdersResultDto(placed, failed));
    }

    private static async Task<string> GenerateUniqueOrderNumber(ICustomerRepository customers, CancellationToken cancellationToken)
    {
        var rnd = new Random();
        for (var i = 0; i < 20; i++)
        {
            var n = $"CRT-{DateTime.UtcNow:yyyyMMdd}-{rnd.Next(100000, 999999)}";
            if (!await customers.OrderNumberExistsAsync(n, cancellationToken))
                return n;
        }

        return $"CRT-{Guid.NewGuid():N}"[..24];
    }

    /// <summary>
    /// Builds alternate packaging-size suggestions when the requested size cannot be fulfilled.
    /// Uses marketplace totals so a size in stock at another vendor still appears.
    /// </summary>
    private static List<VariantStockSuggestionDto> BuildVariantSuggestions(
        VendorProductListingAggregate agg,
        Guid requestedVariantId)
    {
        var stockSource = agg.MarketplaceVariantInventory.Count > 0
            ? agg.MarketplaceVariantInventory
            : agg.VariantInventory;

        return stockSource
            .Where(vi => vi.ProductVariantId != requestedVariantId && vi.AvailableQuantity > 0)
            .OrderByDescending(vi => vi.AvailableQuantity)
            .Select(vi =>
            {
                var variant = agg.Variants.FirstOrDefault(v => v.Id == vi.ProductVariantId.ToString());
                return new VariantStockSuggestionDto(
                    vi.ProductVariantId,
                    variant?.Sku ?? string.Empty,
                    variant?.SizeValue ?? 0m,
                    variant?.SizeUnit ?? string.Empty,
                    variant?.BuyPrice ?? 0m,
                    vi.AvailableQuantity);
            })
            .ToList();
    }
}

public sealed record GetCustomerOrdersQuery(Guid CustomerId) : IQuery<List<CustomerOrderDto>>;

internal sealed class GetCustomerOrdersQueryHandler(
    ICustomerRepository customers,
    ISequentialDispatchService dispatch)
    : IQueryHandler<GetCustomerOrdersQuery, List<CustomerOrderDto>>
{
    public async Task<Result<List<CustomerOrderDto>>> Handle(GetCustomerOrdersQuery request, CancellationToken cancellationToken)
    {
        var rows = await customers.GetCustomerOrdersAsync(request.CustomerId, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        // Browser refresh / navigation aborts HttpContext.RequestAborted. Do not pass that
        // token into dispatch reconciliation: cancelling mid-update leaves inconsistent
        // offer/order state and surfaces OperationCanceledException while debugging.
        // Completed responses (web + mobile) are unchanged; only aborted requests differ.
        if (!cancellationToken.IsCancellationRequested)
        {
            var changed = false;
            foreach (var row in rows)
            {
                changed |= await dispatch.ReconcileAwaitingOrderAsync(
                    row.Order.Id, now, DispatchStateReconciler.SideEffectToken);
            }

            if (changed)
            {
                await dispatch.PersistAsync(DispatchStateReconciler.SideEffectToken);
                if (!cancellationToken.IsCancellationRequested)
                {
                    rows = await customers.GetCustomerOrdersAsync(request.CustomerId, cancellationToken);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var list = new List<CustomerOrderDto>();
        foreach (var row in rows)
        {
            var o = row.Order;
            var listing = row.Listing;
            var vendorName = listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor";
            var title = listing?.ListingTitle ?? "Listing unavailable";
            if (!string.IsNullOrEmpty(row.VariantDescription))
            {
                title += $" ({row.VariantDescription})";
            }
            list.Add(new CustomerOrderDto(
                o.Id,
                o.OrderNumber,
                o.VendorProductListingId,
                title,
                vendorName ?? "Vendor",
                listing?.VendorId ?? Guid.Empty,
                CustomerOrderStatusMapper.ToDisplay(o.Status),
                o.StartDate,
                o.EndDate,
                o.TotalAmount,
                o.DepositAmount,
                o.ServiceFeeAmount,
                o.DistanceFeeAmount,
                o.ExpressFeeAmount,
                o.GstAmount,
                o.OrderType,
                o.Quantity,
                o.RentalDays,
                o.RentalPeriodUnit,
                row.ListingPrimaryImageUrl,
                ProductVariantId: o.ProductVariantId,
                DoctorId: row.Doctor?.Id,
                DoctorName: row.Doctor?.FullName,
                DoctorSpecialization: row.Doctor?.Specialization,
                HospitalId: null,
                HospitalName: null,
                HospitalCity: null,
                DoctorContactNumber: row.Doctor?.ContactNumber,
                DoctorUniqueCode: row.Doctor?.UniqueCode,
                RentalPricingPlanId: o.RentalPricingPlanId,
                RentalDurationLabel: o.RentalDurationLabel,
                RentalDurationDays: o.RentalDurationDays,
                RentalNormalPrice: o.RentalNormalPrice,
                RentalDiscountType: o.RentalDiscountType,
                RentalDiscountValue: o.RentalDiscountValue,
                RentalFinalPrice: o.RentalFinalPrice,
                IsExtended: o.IsExtended,
                DiscountCode: o.DiscountCode,
                DiscountAmount: o.DiscountAmount,
                CreatedOnUtc: o.CreatedOnUtc.Kind == DateTimeKind.Local
                    ? o.CreatedOnUtc.ToUniversalTime()
                    : DateTime.SpecifyKind(o.CreatedOnUtc, DateTimeKind.Utc)));
        }

        var withReturns = await OrderReturnMapper.AttachAsync(customers, list, cancellationToken);
        return Result.Success(await OrderCancellationMapper.AttachAsync(customers, withReturns, cancellationToken));
    }
}

public sealed record GetCustomerOrderDetailQuery(Guid CustomerId, Guid OrderId) : IQuery<CustomerOrderDto>;

internal sealed class GetCustomerOrderDetailQueryHandler(
    ICustomerRepository customers,
    IVendorFileUrlResolver fileUrlResolver,
    ISequentialDispatchService dispatch)
    : IQueryHandler<GetCustomerOrderDetailQuery, CustomerOrderDto>
{
    public async Task<Result<CustomerOrderDto>> Handle(GetCustomerOrderDetailQuery request, CancellationToken cancellationToken)
    {
        // See GetCustomerOrdersQueryHandler — reconcile side-effects must not use RequestAborted.
        if (!cancellationToken.IsCancellationRequested)
        {
            var changed = await dispatch.ReconcileAwaitingOrderAsync(
                request.OrderId, DateTimeOffset.UtcNow, DispatchStateReconciler.SideEffectToken);
            if (changed)
                await dispatch.PersistAsync(DispatchStateReconciler.SideEffectToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var row = await customers.GetCustomerOrderAsync(request.CustomerId, request.OrderId, cancellationToken);
        if (row is null)
            return Result.Failure<CustomerOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var o = row.Order;
        var listing = row.Listing;
        var vendorName = listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor";
        var title = listing?.ListingTitle ?? "Listing unavailable";
        if (!string.IsNullOrEmpty(row.VariantDescription))
        {
            title += $" ({row.VariantDescription})";
        }
        var files = await customers.GetCustomerOrderPrescriptionFilesAsync(o.Id, cancellationToken);
        var listingAggregate = await customers.GetListingForCustomerAsync(o.VendorProductListingId, cancellationToken);
        var dto = new CustomerOrderDto(
            o.Id,
            o.OrderNumber,
            o.VendorProductListingId,
            title,
            vendorName ?? "Vendor",
            listing?.VendorId ?? Guid.Empty,
            CustomerOrderStatusMapper.ToDisplay(o.Status),
            o.StartDate,
            o.EndDate,
            o.TotalAmount,
            o.DepositAmount,
            o.ServiceFeeAmount,
            o.DistanceFeeAmount,
            o.ExpressFeeAmount,
            o.GstAmount,
            o.OrderType,
            o.Quantity,
            o.RentalDays,
            o.RentalPeriodUnit,
            row.ListingPrimaryImageUrl,
            ProductVariantId: o.ProductVariantId,
            DoctorId: row.Doctor?.Id,
            DoctorName: row.Doctor?.FullName,
            DoctorSpecialization: row.Doctor?.Specialization,
            HospitalId: null,
            HospitalName: null,
            HospitalCity: null,
            DoctorContactNumber: row.Doctor?.ContactNumber,
            DoctorUniqueCode: row.Doctor?.UniqueCode,
            RentalPricingPlanId: o.RentalPricingPlanId,
            RentalDurationLabel: o.RentalDurationLabel,
            RentalDurationDays: o.RentalDurationDays,
            RentalNormalPrice: o.RentalNormalPrice,
            RentalDiscountType: o.RentalDiscountType,
            RentalDiscountValue: o.RentalDiscountValue,
            RentalFinalPrice: o.RentalFinalPrice,
            PrescriptionFiles: files.Select(f => CustomerPrescriptionRules.ToDto(f, fileUrlResolver)).ToList(),
            IsExtended: o.IsExtended,
            DiscountCode: o.DiscountCode,
            DiscountAmount: o.DiscountAmount,
            PrescriptionRequired: listingAggregate?.CategoryPrescriptionRequired ?? false);
        var withReturn = await OrderReturnMapper.AttachAsync(customers, dto, cancellationToken);
        return Result.Success(await OrderCancellationMapper.AttachAsync(customers, withReturn, cancellationToken));
    }
}

public static class CustomerOrderStatusMapper
{
    public static string ToDisplay(string status) => status.ToLowerInvariant() switch
    {
        "pending" => "Pending",
        "awaiting_payment" => "Awaiting payment",
        "awaiting_vendor_acceptance" => "Awaiting vendor acceptance",
        "confirmed" => "Confirmed",
        "in_transit" => "In transit",
        "active" => "Active",
        "returned" => "Returned",
        "dispatch_failed" => "Dispatch failed",
        "cancelled" => "Cancelled",
        "bought_out" => "Bought out",
        _ => status
    };
}

/// <summary>Cancel pending rental request (local state only until vendor workflow exists).</summary>
/// <param name="Expired">
/// True when the system cancels an unpaid checkout draft that was abandoned. Only works on
/// <c>awaiting_payment</c> orders and sends the customer a quiet in-app note, no SMS.
/// </param>
/// <param name="SystemCancelReason">
/// Reason recorded for a system cancel (<see cref="OrderCancelReasons"/>); defaults to
/// <c>payment_not_completed</c>. Ignored unless <paramref name="Expired"/> is true.
/// </param>
public sealed record CancelCustomerOrderCommand(
    Guid CustomerId,
    Guid OrderId,
    bool Expired = false,
    bool NotifyCustomer = true,
    string? SystemCancelReason = null) : ICommand<CustomerOrderDto>;

internal sealed class CancelCustomerOrderCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IVendorUploadStorageService uploadStorage,
    CustomerSmsNotifier customerSms)
    : ICommandHandler<CancelCustomerOrderCommand, CustomerOrderDto>
{
    public async Task<Result<CustomerOrderDto>> Handle(CancelCustomerOrderCommand request, CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderAsync(request.CustomerId, request.OrderId, cancellationToken);
        if (row is null)
            return Result.Failure<CustomerOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var o = row.Order;
        var isCancellable =
            string.Equals(o.Status, "pending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(o.Status, "awaiting_payment", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(o.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase);
        if (!isCancellable)
            return Result.Failure<CustomerOrderDto>(new Error("customers.order_not_cancellable", "Only pending orders can be cancelled.", ErrorCategory.Validation));

        // A paid order must never be cancelled by the expiry job (it may have been paid a moment ago).
        if (request.Expired && !string.Equals(o.Status, "awaiting_payment", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<CustomerOrderDto>(new Error("customers.order_not_cancellable", "Order is no longer awaiting payment.", ErrorCategory.Validation));

        var agg = await customers.GetListingForCustomerAsync(o.VendorProductListingId, cancellationToken);
        if (agg is null)
            return Result.Failure<CustomerOrderDto>(new Error("customers.listing_not_found", "Listing not found.", ErrorCategory.NotFound));

        // Stock is only reserved when a vendor accepts a PAID order. An unpaid draft
        // (awaiting_payment) and an order still waiting for a vendor never reserved anything,
        // so there is nothing to give back (giving it back would inflate stock).
        var holdsReservedStock =
            !string.Equals(o.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(o.Status, "awaiting_payment", StringComparison.OrdinalIgnoreCase);
        if (holdsReservedStock)
        {
            if (o.ProductVariantId.HasValue)
            {
                var variantInv = await vendors.GetVariantInventoryByListingIdAsync(o.VendorProductListingId, cancellationToken);
                var specificVariant = variantInv.FirstOrDefault(vi => vi.ProductVariantId == o.ProductVariantId.Value);
                if (specificVariant is not null)
                {
                    specificVariant.AvailableQuantity += o.Quantity;
                    specificVariant.ReservedQuantity = Math.Max(0, specificVariant.ReservedQuantity - o.Quantity);
                    await vendors.UpsertVariantInventoryAsync(specificVariant, cancellationToken);
                }
                
                // Sync global aggregates
                var refreshed = await vendors.GetVariantInventoryByListingIdAsync(o.VendorProductListingId, cancellationToken);
                var totalAvailable = refreshed.Sum(x => x.AvailableQuantity);
                var totalStock = refreshed.Sum(x => x.TotalQuantity);
                var totalReserved = refreshed.Sum(x => x.ReservedQuantity);

                var listing = await vendors.GetVendorProductListingByIdAsync(agg.VendorId, o.VendorProductListingId, cancellationToken);
                if (listing is not null)
                {
                    listing.AvailableQuantity = totalAvailable;
                    await vendors.UpdateVendorProductListingAsync(listing, cancellationToken);
                }

                var inventory = await vendors.GetVendorInventoryByListingIdAsync(o.VendorProductListingId, cancellationToken);
                if (inventory is not null)
                {
                    inventory.AvailableQuantity = totalAvailable;
                    inventory.TotalQuantity = totalStock;
                    inventory.ReservedQuantity = totalReserved;
                    await vendors.UpsertVendorInventoryAsync(inventory, cancellationToken);
                    var movement = new VendorInventoryMovement
                    {
                        VendorInventoryId = inventory.Id,
                        MovementType = "reservation_released",
                        Quantity = o.Quantity,
                        ReferenceType = "customer_rental_order",
                        ReferenceId = o.Id,
                        Notes = $"Cancellation {o.OrderNumber} (Variant {specificVariant?.ProductVariant?.Sku ?? "Selected size"})",
                        EventAt = DateTimeOffset.UtcNow,
                    };
                    await vendors.AddVendorInventoryMovementAsync(movement, cancellationToken);
                }
            }
            else
            {
                var inventory = await vendors.GetVendorInventoryByListingIdAsync(o.VendorProductListingId, cancellationToken);
                if (inventory is not null)
                {
                    inventory.AvailableQuantity += o.Quantity;
                    inventory.ReservedQuantity = Math.Max(0, inventory.ReservedQuantity - o.Quantity);
                    await vendors.UpsertVendorInventoryAsync(inventory, cancellationToken);
                    var movement = new VendorInventoryMovement
                    {
                        VendorInventoryId = inventory.Id,
                        MovementType = "reservation_released",
                        Quantity = o.Quantity,
                        ReferenceType = "customer_rental_order",
                        ReferenceId = o.Id,
                        Notes = $"Cancellation {o.OrderNumber}",
                        EventAt = DateTimeOffset.UtcNow,
                    };
                    await vendors.AddVendorInventoryMovementAsync(movement, cancellationToken);
                }
                else
                {
                    var listing = await vendors.GetVendorProductListingByIdAsync(agg.VendorId, o.VendorProductListingId, cancellationToken);
                    if (listing is not null)
                    {
                        listing.AvailableQuantity += o.Quantity;
                        await vendors.UpdateVendorProductListingAsync(listing, cancellationToken);
                    }
                }
            }
        }

        o.Status = "cancelled";
        if (request.Expired)
            o.RecordCancellation(CancellationActors.System, request.SystemCancelReason ?? OrderCancelReasons.PaymentNotCompleted);
        else
            o.RecordCancellation(CancellationActors.Customer, OrderCancelReasons.CustomerRequest);
        await customers.RemoveAwaitingPaymentNotificationsAsync(o.Id, cancellationToken);
        await DispatchOfferClosing.CloseForOrderAsync(
            customers,
            vendors,
            o.Id,
            o.OrderNumber,
            $"The customer cancelled {o.OrderNumber} before it was accepted. This request is closed.",
            cancellationToken);
        // Customer cancel: close photo request + delete images from S3.
        await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
            customers, uploadStorage, o.Id, closedReason: "cancelled", deletedBy: request.CustomerId, cancellationToken);
        await customers.UpdateCustomerRentalOrderAsync(o, cancellationToken);
        var openedCancel = await OrderCancellationRefunds.TryOpenAsync(
            customers,
            o,
            CancellationOutcomes.Cancelled,
            request.Expired ? CancellationActors.System : CancellationActors.Customer,
            request.Expired ? null : o.Customer?.FullName,
            cancellationToken);
        if (openedCancel.IsFailure)
            return Result.Failure<CustomerOrderDto>(openedCancel.Errors[0]);

        var listingTitleForNotif = row.Listing?.ListingTitle ?? agg.ListingTitle ?? "Listing unavailable";
        if (!string.IsNullOrEmpty(row.VariantDescription))
        {
            listingTitleForNotif += $" ({row.VariantDescription})";
        }
        if (request.NotifyCustomer)
            await customers.AddCustomerNotificationAsync(
            new CustomerNotification
            {
                Id = Guid.NewGuid(),
                CustomerId = request.CustomerId,
                Title = request.Expired ? $"Order {o.OrderNumber} not placed" : $"Order {o.OrderNumber} cancelled",
                Body = request.Expired
                    ? $"Payment for \"{listingTitleForNotif}\" was not completed, so the request was cancelled and nothing was charged. You can place it again anytime."
                    : openedCancel.Value is null
                        ? $"Your rental request for \"{listingTitleForNotif}\" was cancelled."
                        : $"Your rental request for \"{listingTitleForNotif}\" was cancelled. BlinksMed will review the payment for this product.",
                NotificationType = CustomerNotificationTypes.OrderCancelled,
                RelatedOrderId = o.Id,
            },
            cancellationToken);
        if (!request.Expired)
        {
            await customerSms.TrySendAsync(
                request.CustomerId,
                SmsTemplates.CustomerOrderCancelled(o.OrderNumber),
                CustomerSmsKind.OrderCancelled,
                cancellationToken);
        }
        await customers.SaveChangesAsync(cancellationToken);
        await vendors.SaveChangesAsync(cancellationToken);

        var listingNav = row.Listing;
        var vendorName = listingNav?.Vendor?.Profile?.BusinessName ?? listingNav?.Vendor?.Email ?? agg.VendorBusinessName ?? "Vendor";
        var listingTitle = listingNav?.ListingTitle ?? agg.ListingTitle ?? "Listing unavailable";
        if (!string.IsNullOrEmpty(row.VariantDescription))
        {
            listingTitle += $" ({row.VariantDescription})";
        }
        var cancelledDto = new CustomerOrderDto(
            o.Id,
            o.OrderNumber,
            o.VendorProductListingId,
            listingTitle,
            vendorName ?? "Vendor",
            listingNav?.VendorId ?? agg.VendorId,
            "Cancelled",
            o.StartDate,
            o.EndDate,
            o.TotalAmount,
            o.DepositAmount,
            o.ServiceFeeAmount,
            o.DistanceFeeAmount,
            o.ExpressFeeAmount,
            o.GstAmount,
            o.OrderType,
            o.Quantity,
            o.RentalDays,
            o.RentalPeriodUnit,
            row.ListingPrimaryImageUrl,
            ProductVariantId: o.ProductVariantId,
            DoctorId: row.Doctor?.Id,
            DoctorName: row.Doctor?.FullName,
            DoctorSpecialization: row.Doctor?.Specialization,
            HospitalId: null,
            HospitalName: null,
            HospitalCity: null,
            DoctorContactNumber: row.Doctor?.ContactNumber,
            DoctorUniqueCode: row.Doctor?.UniqueCode,
            RentalPricingPlanId: o.RentalPricingPlanId,
            RentalDurationLabel: o.RentalDurationLabel,
            RentalDurationDays: o.RentalDurationDays,
            RentalNormalPrice: o.RentalNormalPrice,
            RentalDiscountType: o.RentalDiscountType,
            RentalDiscountValue: o.RentalDiscountValue,
            RentalFinalPrice: o.RentalFinalPrice,
            IsExtended: o.IsExtended);
        var withReturn = await OrderReturnMapper.AttachAsync(customers, cancelledDto, cancellationToken);
        return Result.Success(await OrderCancellationMapper.AttachAsync(customers, withReturn, cancellationToken));
    }
}
