using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;

namespace Prilixor.VendorPortal.Application.Customers;

public sealed record UploadCustomerProfilePhotoCommand(
    Guid CustomerId,
    string OriginalFileName,
    string? ContentType,
    byte[] FileBytes,
    Uri RequestPublicBaseUri) : ICommand<CustomerProfileDto>;

internal sealed class UploadCustomerProfilePhotoCommandHandler(
    ICustomerRepository customers,
    IVendorUploadStorageService uploadStorage,
    IVendorFileUrlResolver fileUrlResolver)
    : ICommandHandler<UploadCustomerProfilePhotoCommand, CustomerProfileDto>
{
    public async Task<Result<CustomerProfileDto>> Handle(
        UploadCustomerProfilePhotoCommand request,
        CancellationToken cancellationToken)
    {
        if (request.FileBytes.LongLength <= 0)
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.profile_photo.missing_file",
                "Choose a photo to upload.",
                ErrorCategory.Validation));
        }

        if (request.FileBytes.LongLength > ProfilePhotoRules.MaxBytes)
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.profile_photo.too_large",
                "Photo must be at most 5 MB.",
                ErrorCategory.Validation));
        }

        if (!ProfilePhotoRules.IsAllowedImage(request.ContentType, request.OriginalFileName))
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.profile_photo.invalid_type",
                "Only JPEG, PNG, or WebP photos are allowed.",
                ErrorCategory.Validation));
        }

        var customer = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || customer.IsDeleted)
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.not_found", "Customer not found.", ErrorCategory.NotFound));
        }

        await using var stream = new MemoryStream(request.FileBytes, writable: false);
        var persist = await uploadStorage.PersistVendorUploadAsync(
            customer.Id.ToString(),
            request.OriginalFileName,
            request.ContentType,
            stream,
            request.RequestPublicBaseUri,
            cancellationToken,
            VendorFileFolderType.ProfilePhotos);

        var previous = customer.ProfilePhotoUrl;
        customer.ProfilePhotoUrl = persist.StoredReference;
        await customers.UpdateCustomerAsync(customer, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(previous) &&
            !string.Equals(previous, persist.StoredReference, StringComparison.Ordinal))
        {
            try
            {
                await uploadStorage.DeleteStoredFileAsync(previous, cancellationToken);
            }
            catch
            {
                // The new photo is already saved; leftover files can be cleaned later.
            }
        }

        return Result.Success(CustomerProfileMapping.ToDto(customer, fileUrlResolver));
    }
}

public sealed record DeleteCustomerProfilePhotoCommand(Guid CustomerId) : ICommand<CustomerProfileDto>;

internal sealed class DeleteCustomerProfilePhotoCommandHandler(
    ICustomerRepository customers,
    IVendorUploadStorageService uploadStorage,
    IVendorFileUrlResolver fileUrlResolver)
    : ICommandHandler<DeleteCustomerProfilePhotoCommand, CustomerProfileDto>
{
    public async Task<Result<CustomerProfileDto>> Handle(
        DeleteCustomerProfilePhotoCommand request,
        CancellationToken cancellationToken)
    {
        var customer = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null || customer.IsDeleted)
        {
            return Result.Failure<CustomerProfileDto>(new Error(
                "customers.not_found", "Customer not found.", ErrorCategory.NotFound));
        }

        var previous = customer.ProfilePhotoUrl;
        customer.ProfilePhotoUrl = null;
        await customers.UpdateCustomerAsync(customer, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(previous))
        {
            try
            {
                await uploadStorage.DeleteStoredFileAsync(previous, cancellationToken);
            }
            catch
            {
                // Account no longer points at the file.
            }
        }

        return Result.Success(CustomerProfileMapping.ToDto(customer, fileUrlResolver));
    }
}
