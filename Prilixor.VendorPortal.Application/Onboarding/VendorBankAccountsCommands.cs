using FluentValidation;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;

namespace Prilixor.VendorPortal.Application.Onboarding;

public sealed record UpsertVendorBankAccountCommand(
    string VendorId,
    string? BankAccountId,
    string AccountHolderName,
    string BankName,
    string AccountNumber,
    string BranchName,
    string IfscCode) : ICommand<VendorBankAccountDto>;

public sealed class UpsertVendorBankAccountCommandValidator : AbstractValidator<UpsertVendorBankAccountCommand>
{
    public UpsertVendorBankAccountCommandValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.AccountHolderName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.AccountNumber)
            .NotEmpty()
            .MaximumLength(100)
            .Must(IndianBankAccountNumber.IsValid)
            .WithMessage(IndianBankAccountNumber.InvalidMessage);
        RuleFor(x => x.BranchName).MaximumLength(255);
        RuleFor(x => x.IfscCode)
            .NotEmpty()
            .MaximumLength(20)
            .Must(IndianIfsc.IsValid)
            .WithMessage(IndianIfsc.InvalidMessage);
    }
}

internal sealed class UpsertVendorBankAccountCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<UpsertVendorBankAccountCommand, VendorBankAccountDto>
{
    public async Task<Result<VendorBankAccountDto>> Handle(UpsertVendorBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<VendorBankAccountDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        var vendor = await repository.GetVendorByIdAsync(vendorId, cancellationToken);
        if (vendor is null)
        {
            return Result.Failure<VendorBankAccountDto>(new Error("vendors.not_found", "Vendor not found.", ErrorCategory.NotFound));
        }

        if (!IndianBankAccountNumber.TryNormalize(request.AccountNumber, out var accountNumber))
        {
            return Result.Failure<VendorBankAccountDto>(new Error(
                "vendors.bank_account.invalid_account_number",
                IndianBankAccountNumber.InvalidMessage,
                ErrorCategory.Validation));
        }

        if (!IndianIfsc.TryNormalize(request.IfscCode, out var ifscCode))
        {
            return Result.Failure<VendorBankAccountDto>(new Error(
                "bank_accounts.invalid_ifsc",
                IndianIfsc.InvalidMessage,
                ErrorCategory.Validation));
        }

        VendorBankAccount entity;
        if (!string.IsNullOrWhiteSpace(request.BankAccountId))
        {
            if (!Guid.TryParse(request.BankAccountId, out var bankAccountId))
            {
                return Result.Failure<VendorBankAccountDto>(new Error("vendors.bank_account.invalid_id", "Bank account id must be a valid UUID.", ErrorCategory.Validation));
            }

            entity = await repository.GetVendorBankAccountByIdAsync(vendorId, bankAccountId, cancellationToken)
                ?? new VendorBankAccount { VendorId = vendorId };
        }
        else
        {
            entity = new VendorBankAccount { VendorId = vendorId };
        }

        entity.AccountHolderName = request.AccountHolderName;
        entity.BankName = request.BankName;
        entity.AccountNumber = accountNumber;
        entity.BranchName = request.BranchName;
        entity.IfscCode = ifscCode;
        entity.VerificationStatus = "pending";
        entity.VerifiedAt = null;

        if (entity.Id == Guid.Empty)
        {
            await repository.AddVendorBankAccountAsync(entity, cancellationToken);
        }
        else
        {
            await repository.UpdateVendorBankAccountAsync(entity, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorBankAccountDto(
            entity.Id.ToString(),
            entity.VendorId.ToString(),
            entity.AccountHolderName,
            entity.BankName,
            entity.AccountNumber,
            entity.BranchName,
            entity.IfscCode,
            entity.VerificationStatus,
            entity.VerifiedAt));
    }
}

public sealed record GetVendorBankAccountsQuery(string VendorId) : IQuery<List<VendorBankAccountDto>>;

internal sealed class GetVendorBankAccountsQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetVendorBankAccountsQuery, List<VendorBankAccountDto>>
{
    public async Task<Result<List<VendorBankAccountDto>>> Handle(GetVendorBankAccountsQuery request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<List<VendorBankAccountDto>>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        var rows = await repository.GetVendorBankAccountsAsync(vendorId, cancellationToken);
        var result = rows.Select(x => new VendorBankAccountDto(
            x.Id.ToString(),
            x.VendorId.ToString(),
            x.AccountHolderName,
            x.BankName,
            x.AccountNumber,
            x.BranchName,
            x.IfscCode,
            x.VerificationStatus,
            x.VerifiedAt)).ToList();

        return Result.Success(result);
    }
}
