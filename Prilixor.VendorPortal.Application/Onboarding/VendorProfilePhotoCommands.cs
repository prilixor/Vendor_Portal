using MediatR;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;

namespace Prilixor.VendorPortal.Application.Onboarding;

public sealed record UploadVendorProfilePhotoCommand(
    Guid VendorId,
    string OriginalFileName,
    string? ContentType,
    byte[] FileBytes,
    Uri RequestPublicBaseUri) : ICommand<VendorProfileDto>;

internal sealed class UploadVendorProfilePhotoCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage,
    IMediator mediator)
    : ICommandHandler<UploadVendorProfilePhotoCommand, VendorProfileDto>
{
    public async Task<Result<VendorProfileDto>> Handle(
        UploadVendorProfilePhotoCommand request,
        CancellationToken cancellationToken)
    {
        if (request.FileBytes.LongLength <= 0)
        {
            return Result.Failure<VendorProfileDto>(new Error(
                "vendors.profile_photo.missing_file",
                "Choose a photo to upload.",
                ErrorCategory.Validation));
        }

        if (request.FileBytes.LongLength > ProfilePhotoRules.MaxBytes)
        {
            return Result.Failure<VendorProfileDto>(new Error(
                "vendors.profile_photo.too_large",
                "Photo must be at most 5 MB.",
                ErrorCategory.Validation));
        }

        if (!ProfilePhotoRules.IsAllowedImage(request.ContentType, request.OriginalFileName))
        {
            return Result.Failure<VendorProfileDto>(new Error(
                "vendors.profile_photo.invalid_type",
                "Only JPEG, PNG, or WebP photos are allowed.",
                ErrorCategory.Validation));
        }

        var vendor = await repository.GetVendorByIdAsync(request.VendorId, cancellationToken);
        if (vendor is null || vendor.IsDeleted)
        {
            return Result.Failure<VendorProfileDto>(new Error(
                "vendors.not_found", "Vendor not found.", ErrorCategory.NotFound));
        }

        await using var stream = new MemoryStream(request.FileBytes, writable: false);
        var persist = await uploadStorage.PersistVendorUploadAsync(
            vendor.Id.ToString(),
            request.OriginalFileName,
            request.ContentType,
            stream,
            request.RequestPublicBaseUri,
            cancellationToken,
            VendorFileFolderType.ProfilePhotos);

        var previous = vendor.ProfilePhotoUrl;
        vendor.ProfilePhotoUrl = persist.StoredReference;
        await repository.UpdateVendorAsync(vendor, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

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

        return await mediator.Send(new GetVendorProfileQuery(vendor.Id.ToString()), cancellationToken);
    }
}

public sealed record DeleteVendorProfilePhotoCommand(Guid VendorId) : ICommand<VendorProfileDto>;

internal sealed class DeleteVendorProfilePhotoCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorUploadStorageService uploadStorage,
    IMediator mediator)
    : ICommandHandler<DeleteVendorProfilePhotoCommand, VendorProfileDto>
{
    public async Task<Result<VendorProfileDto>> Handle(
        DeleteVendorProfilePhotoCommand request,
        CancellationToken cancellationToken)
    {
        var vendor = await repository.GetVendorByIdAsync(request.VendorId, cancellationToken);
        if (vendor is null || vendor.IsDeleted)
        {
            return Result.Failure<VendorProfileDto>(new Error(
                "vendors.not_found", "Vendor not found.", ErrorCategory.NotFound));
        }

        var previous = vendor.ProfilePhotoUrl;
        vendor.ProfilePhotoUrl = null;
        await repository.UpdateVendorAsync(vendor, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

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

        return await mediator.Send(new GetVendorProfileQuery(vendor.Id.ToString()), cancellationToken);
    }
}
