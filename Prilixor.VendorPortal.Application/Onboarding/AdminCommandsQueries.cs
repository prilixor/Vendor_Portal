using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.VendorPortal.Domain.Options;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using Prilixor.Shared.Extensions;
using Prilixor.VendorPortal.Application.Customers;
using Prilixor.VendorPortal.Application.Services;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.Application.Onboarding;

public sealed record RegisterAdminUserCommand(
    string Email,
    string Password,
    string FullName,
    string Role,
    bool IsActive,
    Guid? RoleId = null,
    Guid? ActorAdminId = null) : ICommand<AdminUserDto>;

public sealed class RegisterAdminUserCommandValidator : AbstractValidator<RegisterAdminUserCommand>
{
    public RegisterAdminUserCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.Role).MaximumLength(64);
    }
}

internal sealed class RegisterAdminUserCommandHandler(
    IVendorOnboardingRepository repository,
    IPasswordHasherService passwordHasherService)
    : ICommandHandler<RegisterAdminUserCommand, AdminUserDto>
{
    public async Task<Result<AdminUserDto>> Handle(RegisterAdminUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAdminUserByEmailAsync(request.Email, cancellationToken);
        if (existing is not null)
        {
            return Result.Failure<AdminUserDto>(new Error("admin.email_exists", "Admin account already exists for this email.", ErrorCategory.Validation));
        }

        AdminRole? roleEntity = null;
        if (request.RoleId is Guid rid)
            roleEntity = await repository.GetAdminRoleByIdAsync(rid, cancellationToken);
        else if (!string.IsNullOrWhiteSpace(request.Role))
            roleEntity = await repository.GetAdminRoleByCodeAsync(request.Role.Trim().ToLowerInvariant(), cancellationToken);

        if (roleEntity is null || !roleEntity.IsActive)
        {
            return Result.Failure<AdminUserDto>(new Error("admin.role_invalid", "Role is required and must be an active admin role.", ErrorCategory.Validation));
        }

        var isSuperAdminRole = string.Equals(roleEntity.Code, SuperAdminRules.RoleCode, StringComparison.OrdinalIgnoreCase);
        if (isSuperAdminRole)
        {
            var count = await repository.CountActiveSuperAdminsAsync(cancellationToken);
            if (count >= SuperAdminRules.MaxSuperAdmins)
            {
                return Result.Failure<AdminUserDto>(new Error(
                    "admin.super_admin_limit",
                    $"At most {SuperAdminRules.MaxSuperAdmins} SuperAdmin accounts are allowed.",
                    ErrorCategory.Validation));
            }
        }

        var entity = new AdminUser
        {
            Email = request.Email.Trim().ToLowerInvariant(),
            PasswordHash = passwordHasherService.HashPassword(request.Password),
            FullName = request.FullName,
            Phone = null,
            PhoneVerifiedAt = null,
            Role = roleEntity.Code,
            RoleId = roleEntity.Id,
            IsActive = request.IsActive,
            IsSystemUser = isSuperAdminRole,
            MustChangePassword = false
        };

        await repository.AddAdminUserAsync(entity, cancellationToken);
        if (request.ActorAdminId is Guid actorId)
        {
            await repository.AddAdminAuditLogAsync(new AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminId = actorId,
                ActionType = "ADMIN_USER_CREATED",
                EntityType = "AdminUser",
                EntityId = entity.Id,
                Notes = $"role={roleEntity.Code}"
            }, cancellationToken);
        }
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(ToDto(entity));
    }

    internal static AdminUserDto ToDto(AdminUser entity) => new(
        entity.Id.ToString(),
        entity.Email,
        entity.FullName,
        entity.AdminRole?.Code ?? entity.Role,
        entity.IsActive,
        entity.LastLoginAt.ToSafeDateTimeOffset(),
        entity.RoleId?.ToString(),
        entity.IsSystemUser,
        entity.MustChangePassword);
}

public sealed record GetAdminUsersQuery : IQuery<List<AdminUserDto>>;

internal sealed class GetAdminUsersQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetAdminUsersQuery, List<AdminUserDto>>
{
    public async Task<Result<List<AdminUserDto>>> Handle(GetAdminUsersQuery request, CancellationToken cancellationToken)
    {
        var rows = await repository.GetAdminUsersAsync(cancellationToken);
        var result = rows.Select(RegisterAdminUserCommandHandler.ToDto).ToList();
        return Result.Success(result);
    }
}

public sealed class AdminUserListResult
{
    public List<AdminUserDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int SuperAdminCount { get; init; }
}

public sealed record GetAdminUserListQuery(
    string? Search,
    int Page = 1,
    int PageSize = 8) : IQuery<AdminUserListResult>;

public sealed class GetAdminUserListQueryValidator : AbstractValidator<GetAdminUserListQuery>
{
    public GetAdminUserListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

internal sealed class GetAdminUserListQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetAdminUserListQuery, AdminUserListResult>
{
    public async Task<Result<AdminUserListResult>> Handle(
        GetAdminUserListQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var (items, totalCount) = await repository.SearchAdminUsersPagedAsync(
            request.Search,
            page,
            pageSize,
            cancellationToken);
        var superAdminCount = await repository.CountActiveSuperAdminsAsync(cancellationToken);

        return Result.Success(new AdminUserListResult
        {
            Items = items.Select(RegisterAdminUserCommandHandler.ToDto).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            SuperAdminCount = superAdminCount,
        });
    }
}

public sealed record UpdateAdminUserCommand(
    Guid TargetAdminId,
    Guid ActorAdminId,
    string? FullName,
    string? Email,
    string? RoleCode,
    Guid? RoleId,
    bool? IsActive) : ICommand<AdminUserDto>;

internal sealed class UpdateAdminUserCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<UpdateAdminUserCommand, AdminUserDto>
{
    public async Task<Result<AdminUserDto>> Handle(UpdateAdminUserCommand request, CancellationToken cancellationToken)
    {
        var target = await repository.GetAdminUserByIdAsync(request.TargetAdminId, cancellationToken);
        if (target is null)
            return Result.Failure<AdminUserDto>(new Error("admin.not_found", "Admin user not found.", ErrorCategory.NotFound));

        var actor = await repository.GetAdminUserByIdAsync(request.ActorAdminId, cancellationToken);
        if (actor is null || !actor.IsActive)
            return Result.Failure<AdminUserDto>(new Error("auth.forbidden", "Actor is not an active admin.", ErrorCategory.Unauthorized));

        var actorIsSuper = string.Equals(actor.AdminRole?.Code ?? actor.Role, SuperAdminRules.RoleCode, StringComparison.OrdinalIgnoreCase);
        var targetIsSuper = string.Equals(target.AdminRole?.Code ?? target.Role, SuperAdminRules.RoleCode, StringComparison.OrdinalIgnoreCase);
        var isSelf = request.TargetAdminId == request.ActorAdminId;

        // Non-super cannot modify any SuperAdmin / system user
        if ((target.IsSystemUser || targetIsSuper) && !actorIsSuper)
        {
            return Result.Failure<AdminUserDto>(new Error(
                "admin.super_admin_protected",
                "Only a SuperAdmin can modify a SuperAdmin account.",
                ErrorCategory.Unauthorized));
        }

        // Self-service via this endpoint: name/email only (password via PATCH /admin/me).
        // Ignore same role/active payloads; reject only if the caller tries to change them.
        if (isSelf)
        {
            var currentRoleCode = (target.AdminRole?.Code ?? target.Role ?? string.Empty).Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(request.RoleCode)
                && !string.Equals(request.RoleCode.Trim(), currentRoleCode, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Failure<AdminUserDto>(new Error(
                    "admin.self_role_active_forbidden",
                    "You cannot change your own role or active status. Update name/email here, or password from your profile.",
                    ErrorCategory.Validation));
            }

            if (request.RoleId is Guid selfRoleId && target.RoleId != selfRoleId)
            {
                return Result.Failure<AdminUserDto>(new Error(
                    "admin.self_role_active_forbidden",
                    "You cannot change your own role or active status. Update name/email here, or password from your profile.",
                    ErrorCategory.Validation));
            }

            if (request.IsActive is bool selfActive && selfActive != target.IsActive)
            {
                return Result.Failure<AdminUserDto>(new Error(
                    "admin.self_role_active_forbidden",
                    "You cannot change your own role or active status. Update name/email here, or password from your profile.",
                    ErrorCategory.Validation));
            }
        }

        // Self profile: name/email only (role/active changes not via this self path unless SuperAdmin editing another)
        if (!string.IsNullOrWhiteSpace(request.FullName))
            target.FullName = request.FullName.Trim();

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (!string.Equals(email, target.Email, StringComparison.OrdinalIgnoreCase))
            {
                var clash = await repository.GetAdminUserByEmailAsync(email, cancellationToken);
                if (clash is not null && clash.Id != target.Id)
                    return Result.Failure<AdminUserDto>(new Error("admin.email_exists", "Email already in use.", ErrorCategory.Validation));
                target.Email = email;
            }
        }

        // Admin accounts are email-only (phone not used).
        target.Phone = null;
        target.PhoneVerifiedAt = null;

        AdminRole? newRole = null;
        if (request.RoleId is Guid rid)
            newRole = await repository.GetAdminRoleByIdAsync(rid, cancellationToken);
        else if (!string.IsNullOrWhiteSpace(request.RoleCode))
            newRole = await repository.GetAdminRoleByCodeAsync(request.RoleCode.Trim().ToLowerInvariant(), cancellationToken);

        if (newRole is not null)
        {
            var becomingSuper = string.Equals(newRole.Code, SuperAdminRules.RoleCode, StringComparison.OrdinalIgnoreCase);
            var leavingSuper = targetIsSuper && !becomingSuper;

            if (!actorIsSuper)
            {
                return Result.Failure<AdminUserDto>(new Error(
                    "admin.role_change_forbidden",
                    "Only a SuperAdmin can change admin roles.",
                    ErrorCategory.Unauthorized));
            }

            if (leavingSuper)
            {
                // Cannot demote a system SuperAdmin via normal edit; and cannot demote last SuperAdmin
                if (target.IsSystemUser && !isSelf)
                {
                    return Result.Failure<AdminUserDto>(new Error(
                        "admin.system_super_admin_locked",
                        "System SuperAdmin cannot be demoted. Transfer root via ops if required.",
                        ErrorCategory.Validation));
                }

                var count = await repository.CountActiveSuperAdminsAsync(cancellationToken);
                if (count <= 1)
                {
                    return Result.Failure<AdminUserDto>(new Error(
                        "admin.last_super_admin",
                        "Cannot demote the last active SuperAdmin.",
                        ErrorCategory.Validation));
                }
            }

            if (becomingSuper && !targetIsSuper)
            {
                var count = await repository.CountActiveSuperAdminsAsync(cancellationToken);
                if (count >= SuperAdminRules.MaxSuperAdmins)
                {
                    return Result.Failure<AdminUserDto>(new Error(
                        "admin.super_admin_limit",
                        $"At most {SuperAdminRules.MaxSuperAdmins} SuperAdmin accounts are allowed.",
                        ErrorCategory.Validation));
                }
            }

            target.Role = newRole.Code;
            target.RoleId = newRole.Id;
            if (becomingSuper)
                target.IsSystemUser = true;
            else if (leavingSuper)
                target.IsSystemUser = false;
        }

        if (request.IsActive is bool active)
        {
            if ((target.IsSystemUser || targetIsSuper) && !active)
            {
                var count = await repository.CountActiveSuperAdminsAsync(cancellationToken);
                if (count <= 1 || (targetIsSuper && count <= 1))
                {
                    return Result.Failure<AdminUserDto>(new Error(
                        "admin.last_super_admin",
                        "Cannot deactivate the last active SuperAdmin.",
                        ErrorCategory.Validation));
                }
                if (target.IsSystemUser && !actorIsSuper)
                {
                    return Result.Failure<AdminUserDto>(new Error(
                        "admin.system_super_admin_locked",
                        "System SuperAdmin cannot be deactivated by a non-SuperAdmin.",
                        ErrorCategory.Unauthorized));
                }
            }
            target.IsActive = active;
        }

        await repository.UpdateAdminUserAsync(target, cancellationToken);
        await repository.AddAdminAuditLogAsync(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = request.ActorAdminId,
            ActionType = "ADMIN_USER_UPDATED",
            EntityType = "AdminUser",
            EntityId = target.Id,
            Notes = $"role={target.Role}; active={target.IsActive}"
        }, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(RegisterAdminUserCommandHandler.ToDto(target));
    }
}

public sealed record GetOwnAdminProfileQuery(Guid AdminId) : IQuery<AdminUserDto>;

internal sealed class GetOwnAdminProfileQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetOwnAdminProfileQuery, AdminUserDto>
{
    public async Task<Result<AdminUserDto>> Handle(GetOwnAdminProfileQuery request, CancellationToken cancellationToken)
    {
        var admin = await repository.GetAdminUserByIdAsync(request.AdminId, cancellationToken);
        if (admin is null || admin.IsDeleted)
            return Result.Failure<AdminUserDto>(new Error("admin.not_found", "Admin user not found.", ErrorCategory.NotFound));

        return Result.Success(RegisterAdminUserCommandHandler.ToDto(admin));
    }
}

public sealed record UpdateOwnAdminProfileCommand(
    Guid AdminId,
    string? FullName,
    string? Email,
    string? CurrentPassword,
    string? NewPassword) : ICommand<AdminUserDto>;

internal sealed class UpdateOwnAdminProfileCommandHandler(
    IVendorOnboardingRepository repository,
    IPasswordHasherService passwordHasher)
    : ICommandHandler<UpdateOwnAdminProfileCommand, AdminUserDto>
{
    public async Task<Result<AdminUserDto>> Handle(UpdateOwnAdminProfileCommand request, CancellationToken cancellationToken)
    {
        var admin = await repository.GetAdminUserByIdAsync(request.AdminId, cancellationToken);
        if (admin is null || !admin.IsActive)
            return Result.Failure<AdminUserDto>(new Error("admin.not_found", "Admin user not found.", ErrorCategory.NotFound));

        if (!string.IsNullOrWhiteSpace(request.FullName))
            admin.FullName = request.FullName.Trim();

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (!string.Equals(email, admin.Email, StringComparison.OrdinalIgnoreCase))
            {
                var clash = await repository.GetAdminUserByEmailAsync(email, cancellationToken);
                if (clash is not null)
                    return Result.Failure<AdminUserDto>(new Error("admin.email_exists", "Email already in use.", ErrorCategory.Validation));
                admin.Email = email;
            }
        }

        // Admin accounts are email-only (phone not used).
        admin.Phone = null;
        admin.PhoneVerifiedAt = null;

        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
                !passwordHasher.VerifyPassword(request.CurrentPassword, admin.PasswordHash))
            {
                return Result.Failure<AdminUserDto>(new Error("auth.invalid_credentials", "Current password is incorrect.", ErrorCategory.Validation));
            }
            if (request.NewPassword.Length < 8)
                return Result.Failure<AdminUserDto>(new Error("auth.invalid_password", "New password must be at least 8 characters.", ErrorCategory.Validation));

            admin.PasswordHash = passwordHasher.HashPassword(request.NewPassword);
            admin.MustChangePassword = false;
        }

        await repository.UpdateAdminUserAsync(admin, cancellationToken);
        await repository.AddAdminAuditLogAsync(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = request.AdminId,
            ActionType = "ADMIN_PROFILE_UPDATED",
            EntityType = "AdminUser",
            EntityId = admin.Id,
            Notes = string.IsNullOrWhiteSpace(request.NewPassword) ? "profile" : "profile+password"
        }, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(RegisterAdminUserCommandHandler.ToDto(admin));
    }
}

public sealed record ForceResetAdminPasswordCommand(
    Guid ActorAdminId,
    Guid TargetAdminId,
    string? NewPassword,
    string? Notes) : ICommand<ForceResetAdminPasswordDto>;

public sealed class ForceResetAdminPasswordCommandValidator : AbstractValidator<ForceResetAdminPasswordCommand>
{
    public ForceResetAdminPasswordCommandValidator()
    {
        RuleFor(x => x.ActorAdminId).NotEmpty();
        RuleFor(x => x.TargetAdminId).NotEmpty();
        RuleFor(x => x.NewPassword)
            .MinimumLength(8)
            .When(x => !string.IsNullOrWhiteSpace(x.NewPassword));
    }
}

internal sealed class ForceResetAdminPasswordCommandHandler(
    IVendorOnboardingRepository repository,
    IPasswordHasherService passwordHasher)
    : ICommandHandler<ForceResetAdminPasswordCommand, ForceResetAdminPasswordDto>
{
    public async Task<Result<ForceResetAdminPasswordDto>> Handle(
        ForceResetAdminPasswordCommand request,
        CancellationToken cancellationToken)
    {
        var actor = await repository.GetAdminUserByIdAsync(request.ActorAdminId, cancellationToken);
        if (actor is null || !actor.IsActive)
        {
            return Result.Failure<ForceResetAdminPasswordDto>(new Error(
                "auth.forbidden",
                "Actor is not an active admin.",
                ErrorCategory.Unauthorized));
        }

        var actorIsSuper = string.Equals(
            actor.AdminRole?.Code ?? actor.Role,
            SuperAdminRules.RoleCode,
            StringComparison.OrdinalIgnoreCase);
        if (!actorIsSuper)
        {
            return Result.Failure<ForceResetAdminPasswordDto>(new Error(
                "admin.super_admin_required",
                "Only a SuperAdmin can reset another admin's password.",
                ErrorCategory.Unauthorized));
        }

        if (request.TargetAdminId == request.ActorAdminId)
        {
            return Result.Failure<ForceResetAdminPasswordDto>(new Error(
                "admin.self_password_reset_forbidden",
                "Use Settings to change your own password.",
                ErrorCategory.Validation));
        }

        var target = await repository.GetAdminUserByIdAsync(request.TargetAdminId, cancellationToken);
        if (target is null || target.IsDeleted)
        {
            return Result.Failure<ForceResetAdminPasswordDto>(new Error(
                "admin.not_found",
                "Admin user not found.",
                ErrorCategory.NotFound));
        }

        var temporaryPassword = string.IsNullOrWhiteSpace(request.NewPassword)
            ? GenerateTemporaryPassword()
            : request.NewPassword.Trim();

        if (temporaryPassword.Length < 8)
        {
            return Result.Failure<ForceResetAdminPasswordDto>(new Error(
                "auth.invalid_password",
                "New password must be at least 8 characters.",
                ErrorCategory.Validation));
        }

        target.PasswordHash = passwordHasher.HashPassword(temporaryPassword);
        target.MustChangePassword = true;
        await repository.UpdateAdminUserAsync(target, cancellationToken);
        await repository.AddAdminAuditLogAsync(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = request.ActorAdminId,
            ActionType = "ADMIN_PASSWORD_FORCE_RESET",
            EntityType = "AdminUser",
            EntityId = target.Id,
            Notes = string.IsNullOrWhiteSpace(request.Notes)
                ? $"Password reset for {target.Email}; must_change_password=true"
                : request.Notes.Trim()
        }, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new ForceResetAdminPasswordDto(
            target.Id.ToString(),
            "Temporary password created. Share it securely — it is shown only once. The user must change it on next login.",
            temporaryPassword,
            true,
            DateTimeOffset.UtcNow));
    }

    private static string GenerateTemporaryPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$";
        Span<byte> bytes = stackalloc byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        var chars = new char[16];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        return new string(chars);
    }
}

public sealed record AddAdminAuditLogCommand(
    string AdminId,
    string ActionType,
    string EntityType,
    string? EntityId,
    string? OldValue,
    string? NewValue,
    string? Notes) : ICommand<AdminAuditLogDto>;

public sealed class AddAdminAuditLogCommandValidator : AbstractValidator<AddAdminAuditLogCommand>
{
    public AddAdminAuditLogCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.ActionType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.EntityType).NotEmpty().MaximumLength(100);
    }
}

internal sealed class AddAdminAuditLogCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<AddAdminAuditLogCommand, AdminAuditLogDto>
{
    public async Task<Result<AdminAuditLogDto>> Handle(AddAdminAuditLogCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<AdminAuditLogDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await repository.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null)
        {
            return Result.Failure<AdminAuditLogDto>(new Error("admin.not_found", "Admin user not found.", ErrorCategory.NotFound));
        }

        Guid? entityId = null;
        if (!string.IsNullOrWhiteSpace(request.EntityId))
        {
            if (!Guid.TryParse(request.EntityId, out var parsedEntityId))
            {
                return Result.Failure<AdminAuditLogDto>(new Error("admin.audit.invalid_entity_id", "Entity id must be a valid UUID.", ErrorCategory.Validation));
            }

            entityId = parsedEntityId;
        }

        var entity = new AdminAuditLog
        {
            AdminId = adminUserId,
            AdminUser = adminUser,
            ActionType = request.ActionType,
            EntityType = request.EntityType,
            EntityId = entityId,
            OldValue = request.OldValue,
            NewValue = request.NewValue,
            Notes = request.Notes,
            CreatedOnUtc = DateTime.UtcNow
        };

        await repository.AddAdminAuditLogAsync(entity, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new AdminAuditLogDto(
            entity.Id.ToString(),
            entity.AdminId.ToString(),
            adminUser?.FullName,
            adminUser?.Email,
            entity.ActionType,
            entity.EntityType,
            entity.EntityId?.ToString(),
            entity.OldValue,
            entity.NewValue,
            entity.Notes,
            entity.CreatedOnUtc.ToSafeDateTimeOffset()));
    }
}

public sealed record GetAdminAuditLogsQuery(string? AdminId) : IQuery<List<AdminAuditLogDto>>;

internal sealed class GetAdminAuditLogsQueryHandler(IVendorOnboardingRepository repository)
    : IQueryHandler<GetAdminAuditLogsQuery, List<AdminAuditLogDto>>
{
    public async Task<Result<List<AdminAuditLogDto>>> Handle(GetAdminAuditLogsQuery request, CancellationToken cancellationToken)
    {
        Guid? adminUserId = null;
        if (!string.IsNullOrWhiteSpace(request.AdminId))
        {
            if (!Guid.TryParse(request.AdminId, out var parsedAdminId))
            {
                return Result.Failure<List<AdminAuditLogDto>>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
            }

            adminUserId = parsedAdminId;
        }

        var rows = await repository.GetAdminAuditLogsAsync(adminUserId, cancellationToken);
        var result = rows.Select(x => new AdminAuditLogDto(
            x.Id.ToString(),
            x.AdminId.ToString(),
            x.AdminUser?.FullName,
            x.AdminUser?.Email,
            x.ActionType,
            x.EntityType,
            x.EntityId?.ToString(),
            x.OldValue,
            x.NewValue,
            x.Notes,
            x.CreatedOnUtc.ToSafeDateTimeOffset())).ToList();

        return Result.Success(result);
    }
}

public sealed record VerifyVendorBankAccountCommand(
    string AdminId,
    string VendorId,
    string BankAccountId,
    string VerificationStatus,
    string? Notes) : ICommand<VendorBankAccountDto>;

public sealed class VerifyVendorBankAccountCommandValidator : AbstractValidator<VerifyVendorBankAccountCommand>
{
    public VerifyVendorBankAccountCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.BankAccountId).NotEmpty();
        RuleFor(x => x.VerificationStatus)
            .NotEmpty()
            .Must(x => x is "approved" or "rejected")
            .WithMessage("Verification status must be either 'approved' or 'rejected'.");
    }
}

internal sealed class VerifyVendorBankAccountCommandHandler(
    IVendorOnboardingRepository repository,
    IMediator mediator,
    VendorSmsNotifier vendorSms)
    : ICommandHandler<VerifyVendorBankAccountCommand, VendorBankAccountDto>
{
    public async Task<Result<VendorBankAccountDto>> Handle(VerifyVendorBankAccountCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<VendorBankAccountDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<VendorBankAccountDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.BankAccountId, out var bankAccountId))
        {
            return Result.Failure<VendorBankAccountDto>(new Error("vendors.bank_account.invalid_id", "Bank account id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await repository.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null || !adminUser.IsActive)
        {
            return Result.Failure<VendorBankAccountDto>(new Error("admin.not_found", "Active admin user not found.", ErrorCategory.NotFound));
        }

        var bankAccount = await repository.GetVendorBankAccountByIdAsync(vendorId, bankAccountId, cancellationToken);
        if (bankAccount is null)
        {
            return Result.Failure<VendorBankAccountDto>(new Error("vendors.bank_account.not_found", "Vendor bank account not found.", ErrorCategory.NotFound));
        }

        var oldStatus = bankAccount.VerificationStatus;
        bankAccount.VerificationStatus = request.VerificationStatus;
        bankAccount.VerifiedAt = request.VerificationStatus == "approved" ? DateTimeOffset.UtcNow : null;

        await repository.UpdateVendorBankAccountAsync(bankAccount, cancellationToken);

        var last4 = GetLast4(bankAccount.AccountNumber);
        var statusChanged = !string.Equals(oldStatus, request.VerificationStatus, StringComparison.OrdinalIgnoreCase);

        if (statusChanged
            && string.Equals(request.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            await mediator.Send(new CreateVendorNotificationCommand(
                vendorId.ToString(),
                "bank_rejected",
                "Bank account verification rejected",
                AdminNotificationMessageBuilder.WithReason(
                    $"Your bank account ending with {last4} was rejected. Please review and resubmit.",
                    request.Notes),
                "in_app",
                "sent"), cancellationToken);
        }

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "VENDOR_BANK_ACCOUNT_VERIFIED",
            EntityType = "VendorBankAccount",
            EntityId = bankAccount.Id,
            OldValue = System.Text.Json.JsonSerializer.Serialize(oldStatus),
            NewValue = System.Text.Json.JsonSerializer.Serialize(request.VerificationStatus),
            Notes = request.Notes,
            CreatedOnUtc = DateTime.UtcNow
        };

        await repository.AddAdminAuditLogAsync(auditLog, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        if (statusChanged
            && (string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase)
                || string.Equals(request.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase)))
        {
            await vendorSms.TrySendAsync(
                vendorId,
                SmsTemplates.VendorBankVerified(
                    string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase),
                    last4),
                VendorSmsKind.BankVerified,
                cancellationToken);
        }

        return Result.Success(new VendorBankAccountDto(
            bankAccount.Id.ToString(),
            bankAccount.VendorId.ToString(),
            bankAccount.AccountHolderName,
            bankAccount.BankName,
            bankAccount.AccountNumber,
            bankAccount.BranchName,
            bankAccount.IfscCode,
            bankAccount.VerificationStatus,
            bankAccount.VerifiedAt));
    }

    private static string GetLast4(string accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            return "N/A";
        }

        var cleaned = accountNumber.Trim();
        return cleaned.Length <= 4 ? cleaned : cleaned[^4..];
    }
}

public sealed record VerifyVendorDocumentCommand(
    string AdminId,
    string VendorId,
    string DocumentId,
    string VerificationStatus,
    string? Notes) : ICommand<VendorDocumentDto>;

public sealed class VerifyVendorDocumentCommandValidator : AbstractValidator<VerifyVendorDocumentCommand>
{
    public VerifyVendorDocumentCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.DocumentId).NotEmpty();
        RuleFor(x => x.VerificationStatus)
            .NotEmpty()
            .Must(x => x is "approved" or "rejected")
            .WithMessage("Verification status must be either 'approved' or 'rejected'.");
    }
}

internal sealed class VerifyVendorDocumentCommandHandler(
    IVendorOnboardingRepository repository,
    IVendorFileUrlResolver fileUrlResolver,
    IMediator mediator,
    VendorSmsNotifier vendorSms)
    : ICommandHandler<VerifyVendorDocumentCommand, VendorDocumentDto>
{
    public async Task<Result<VendorDocumentDto>> Handle(VerifyVendorDocumentCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<VendorDocumentDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<VendorDocumentDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.DocumentId, out var documentId))
        {
            return Result.Failure<VendorDocumentDto>(new Error("vendors.documents.invalid_id", "Document id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await repository.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null || !adminUser.IsActive)
        {
            return Result.Failure<VendorDocumentDto>(new Error("admin.not_found", "Active admin user not found.", ErrorCategory.NotFound));
        }

        var document = await repository.GetVendorDocumentByIdAsync(vendorId, documentId, cancellationToken);
        if (document is null)
        {
            return Result.Failure<VendorDocumentDto>(new Error("vendors.documents.not_found", "Vendor document not found.", ErrorCategory.NotFound));
        }

        var oldStatus = document.VerificationStatus;
        document.VerificationStatus = request.VerificationStatus;
        document.VerifiedAt = request.VerificationStatus == "approved" ? DateTimeOffset.UtcNow : null;
        document.RejectionReason = request.VerificationStatus == "rejected" ? request.Notes : null;

        await repository.UpdateVendorDocumentAsync(document, cancellationToken);

        // For active vendors, check if all documents are approved and restore registration stage
        if (string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase))
        {
            var vendor = await repository.GetVendorByIdAsync(vendorId, cancellationToken);
            if (vendor != null && vendor.AccountStatus == "active" && vendor.RegistrationStage != "approved")
            {
                var allDocuments = await repository.GetVendorDocumentsAsync(vendorId, cancellationToken);
                var allApproved = allDocuments.All(d => d.VerificationStatus == "approved" && !d.IsDeleted);
                
                if (allApproved && allDocuments.Any())
                {
                    vendor.RegistrationStage = "approved";
                }
            }
        }

        var statusChanged = !string.Equals(oldStatus, request.VerificationStatus, StringComparison.OrdinalIgnoreCase);

        if (statusChanged
            && string.Equals(request.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            await mediator.Send(new CreateVendorNotificationCommand(
                vendorId.ToString(),
                "document_rejected",
                "Document verification rejected",
                AdminNotificationMessageBuilder.WithReason(
                    $"Your {document.DocumentType} document was rejected. Please update and resubmit.",
                    request.Notes),
                "in_app",
                "sent"), cancellationToken);
        }

        if (statusChanged
            && string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase))
        {
            await mediator.Send(new CreateVendorNotificationCommand(
                vendorId.ToString(),
                "document_verified",
                "Document verified successfully",
                $"Your {document.DocumentType} document has been verified and approved.",
                "in_app",
                "sent"), cancellationToken);
        }

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "VENDOR_DOCUMENT_VERIFIED",
            EntityType = "VendorDocument",
            EntityId = document.Id,
            OldValue = System.Text.Json.JsonSerializer.Serialize(oldStatus),
            NewValue = System.Text.Json.JsonSerializer.Serialize(request.VerificationStatus),
            Notes = request.Notes,
            CreatedOnUtc = DateTime.UtcNow
        };
        await repository.AddAdminAuditLogAsync(auditLog, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        if (statusChanged
            && (string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase)
                || string.Equals(request.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase)))
        {
            await vendorSms.TrySendAsync(
                vendorId,
                SmsTemplates.VendorDocumentVerified(
                    string.Equals(request.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase),
                    document.DocumentType),
                VendorSmsKind.DocumentVerified,
                cancellationToken);
        }

        return Result.Success(new VendorDocumentDto(
            document.Id.ToString(),
            document.VendorId.ToString(),
            document.DocumentType,
            fileUrlResolver.Resolve(document.FileUrl),
            document.DocumentNumber,
            document.VerificationStatus,
            document.RejectionReason,
            document.VerifiedAt,
            document.OriginalFileName));
    }
}

public sealed record VerifyVendorListingCommand(
    string AdminId,
    string VendorId,
    string ListingId,
    string ListingStatus,
    string? Notes) : ICommand<VendorProductListingDto>;

public sealed class VerifyVendorListingCommandValidator : AbstractValidator<VerifyVendorListingCommand>
{
    public VerifyVendorListingCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.ListingId).NotEmpty();
        RuleFor(x => x.ListingStatus)
            .NotEmpty()
            .Must(x => x is "approved" or "rejected")
            .WithMessage("Listing status must be either 'approved' or 'rejected'.");
    }
}

internal sealed class VerifyVendorListingCommandHandler(IVendorOnboardingRepository repository)
    : ICommandHandler<VerifyVendorListingCommand, VendorProductListingDto>
{
    public async Task<Result<VendorProductListingDto>> Handle(VerifyVendorListingCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<VendorProductListingDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.ListingId, out var listingId))
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.invalid_id", "Listing id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await repository.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null || !adminUser.IsActive)
        {
            return Result.Failure<VendorProductListingDto>(new Error("admin.not_found", "Active admin user not found.", ErrorCategory.NotFound));
        }

        var listing = await repository.GetVendorProductListingByIdAsync(vendorId, listingId, cancellationToken);
        if (listing is null)
        {
            return Result.Failure<VendorProductListingDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));
        }

        var oldStatus = listing.ListingStatus;
        listing.ListingStatus = request.ListingStatus;
        await repository.UpdateVendorProductListingAsync(listing, cancellationToken);

        if (!string.Equals(oldStatus, "rejected", StringComparison.OrdinalIgnoreCase)
            && string.Equals(request.ListingStatus, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            var notification = new VendorNotification
            {
                VendorId = vendorId,
                NotificationType = "listing_rejected",
                Title = "Listing review rejected",
                Message = AdminNotificationMessageBuilder.WithReason(
                    $"Your listing '{listing.ListingTitle}' was rejected. Please update and resubmit.",
                    request.Notes),
                Channel = "in_app",
                Status = "sent",
                SentAt = DateTimeOffset.UtcNow
            };
            await repository.AddVendorNotificationAsync(notification, cancellationToken);
        }

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "VENDOR_LISTING_VERIFIED",
            EntityType = "VendorProductListing",
            EntityId = listing.Id,
            OldValue = System.Text.Json.JsonSerializer.Serialize(oldStatus),
            NewValue = System.Text.Json.JsonSerializer.Serialize(request.ListingStatus),
            Notes = request.Notes
        };
        await repository.AddAdminAuditLogAsync(auditLog, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new VendorProductListingDto(
            listing.Id.ToString(),
            listing.VendorId.ToString(),
            listing.ProductId.ToString(),
            listing.ListingTitle,
            listing.DailyRent,
            listing.WeeklyRent,
            listing.MonthlyRent,
            listing.SecurityDeposit,
            listing.AvailableQuantity,
            listing.ListingStatus,
            0));
    }
}

public sealed record ForceResetVendorPasswordCommand(
    string AdminId,
    string VendorId,
    string NewPassword,
    string? Notes) : ICommand<AdminPasswordResetDto>;

public sealed class ForceResetVendorPasswordCommandValidator : AbstractValidator<ForceResetVendorPasswordCommand>
{
    public ForceResetVendorPasswordCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8);
    }
}

internal sealed class ForceResetVendorPasswordCommandHandler(
    IVendorOnboardingRepository repository,
    IPasswordHasherService passwordHasherService)
    : ICommandHandler<ForceResetVendorPasswordCommand, AdminPasswordResetDto>
{
    public async Task<Result<AdminPasswordResetDto>> Handle(ForceResetVendorPasswordCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<AdminPasswordResetDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        if (!Guid.TryParse(request.VendorId, out var vendorId))
        {
            return Result.Failure<AdminPasswordResetDto>(new Error("vendors.invalid_id", "Vendor id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await repository.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null || !adminUser.IsActive)
        {
            return Result.Failure<AdminPasswordResetDto>(new Error("admin.not_found", "Active admin user not found.", ErrorCategory.NotFound));
        }

        var vendor = await repository.GetVendorByIdAsync(vendorId, cancellationToken);
        if (vendor is null || vendor.IsDeleted)
        {
            return Result.Failure<AdminPasswordResetDto>(new Error("vendors.not_found", "Vendor not found.", ErrorCategory.NotFound));
        }

        vendor.PasswordHash = passwordHasherService.HashPassword(request.NewPassword);
        await repository.UpdateVendorAsync(vendor, cancellationToken);

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "VENDOR_PASSWORD_FORCE_RESET",
            EntityType = "Vendor",
            EntityId = vendorId,
            OldValue = null,
            NewValue = System.Text.Json.JsonSerializer.Serialize("password_reset"),
            Notes = request.Notes
        };
        await repository.AddAdminAuditLogAsync(auditLog, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return Result.Success(new AdminPasswordResetDto(
            vendorId.ToString(),
            "Vendor password reset successfully.",
            DateTimeOffset.UtcNow));
    }
}

internal static class AdminNotificationMessageBuilder
{
    public static string WithReason(string baseMessage, string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return baseMessage;
        }

        return $"{baseMessage} Reason: {notes.Trim()}";
    }

    public static string ClosedOrderCustomerBody(CustomerOrderCancellationRefund? row, bool dispatchFailed)
    {
        if (row is not null && !OrderCancellationRefunds.BlocksRedispatch(row))
        {
            return dispatchFailed
                ? "No vendor could take this product. BlinksMed will review the payment before anything is sent back."
                : "This product was cancelled. BlinksMed will review the payment before anything is sent back.";
        }

        return dispatchFailed
            ? "No vendor could take this product."
            : "This product was cancelled.";
    }
}

public sealed record UpdateAdminOrderStatusCommand(string AdminId, Guid OrderId, string Status, List<string>? AssetTags = null) : ICommand<AdminOrderDto>;

public sealed class UpdateAdminOrderStatusCommandValidator : AbstractValidator<UpdateAdminOrderStatusCommand>
{
    public UpdateAdminOrderStatusCommandValidator()
    {
        RuleFor(x => x.AdminId).NotEmpty();
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Status).NotEmpty();
    }
}

internal sealed class UpdateAdminOrderStatusCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<UpdateAdminOrderStatusCommand, AdminOrderDto>
{
    public async Task<Result<AdminOrderDto>> Handle(UpdateAdminOrderStatusCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
        {
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));
        }

        var adminUser = await vendors.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        if (adminUser is null || !adminUser.IsActive)
        {
            return Result.Failure<AdminOrderDto>(new Error("admin.not_found", "Active admin user not found.", ErrorCategory.NotFound));
        }

        var order = await customers.GetCustomerOrderEntityByIdAsync(request.OrderId, cancellationToken);
        if (order is null || order.IsDeleted)
            return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var current = order.Status.Trim().ToLowerInvariant();
        var target = request.Status.Trim().ToLowerInvariant();
        
        if (current == target)
            return await BuildOrderDto(customers, order.Id, cancellationToken);

        if (current == "dispatch_failed")
        {
            return Result.Failure<AdminOrderDto>(new Error(
                "admin.dispatch_failed_stays",
                "Dispatch failed stays dispatch failed. Refund the payment from the cancellation card, or reassign before that refund is sent.",
                ErrorCategory.Validation));
        }

        var listing = await customers.GetListingForCustomerAsync(order.VendorProductListingId, cancellationToken);
        if (listing is null)
            return Result.Failure<AdminOrderDto>(new Error("vendors.listing.not_found", "Vendor listing not found.", ErrorCategory.NotFound));

        var inventory = await vendors.GetVendorInventoryByListingIdAsync(listing.ListingId, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (target == "in_transit" || target == "active")
        {
            var assignedAssets = await customers.GetCustomerRentalOrderAssetsAsync(order.Id, cancellationToken);
            if (request.AssetTags is { Count: > 0 } && !assignedAssets.Any())
            {
                if (request.AssetTags.Count != order.Quantity)
                {
                    return Result.Failure<AdminOrderDto>(new Error("admin.order.asset_count_mismatch", $"Expected {order.Quantity} asset tags, got {request.AssetTags.Count}.", ErrorCategory.Validation));
                }

                if (request.AssetTags.Distinct().Count() != request.AssetTags.Count)
                {
                    return Result.Failure<AdminOrderDto>(new Error("admin.order.asset_duplicate", "Duplicate asset tags provided in the request.", ErrorCategory.Validation));
                }

                foreach (var tag in request.AssetTags)
                {
                    var asset = await vendors.GetVendorProductAssetByTagGlobalAsync(listing.VendorId, tag, cancellationToken);
                    if (asset is not null && asset.VendorProductListingId != listing.ListingId)
                    {
                        return Result.Failure<AdminOrderDto>(new Error("admin.order.asset_duplicate_global", $"Asset tag {tag} already belongs to another product ({asset.VendorProductListing?.ListingTitle ?? "Unknown"}).", ErrorCategory.Validation));
                    }

                    if (asset is null)
                    {
                        asset = new VendorProductAsset
                        {
                            VendorProductListingId = listing.ListingId,
                            AssetTag = tag,
                            Status = "available",
                            Condition = "Good",
                            CreatedBy = listing.VendorId
                        };
                        await vendors.AddVendorProductAssetAsync(asset, cancellationToken);
                        await vendors.SaveChangesAsync(cancellationToken);
                    }

                    if (asset.Status == "rented" || asset.Status == "sold")
                    {
                        return Result.Failure<AdminOrderDto>(new Error("admin.order.asset_unavailable", $"Asset {tag} is currently {asset.Status}.", ErrorCategory.Validation));
                    }

                    asset.Status = order.OrderType == "buy" ? "sold" : "rented";
                    await vendors.UpdateVendorProductAssetAsync(asset, cancellationToken);

                    var orderAsset = new CustomerRentalOrderAsset
                    {
                        CustomerRentalOrderId = order.Id,
                        VendorProductAssetId = asset.Id
                    };
                    await customers.AddCustomerRentalOrderAssetAsync(orderAsset, cancellationToken);
                }
            }
        }

        if (target == "active")
        {
            if (order.OrderType == "rent")
            {
                order.StartDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
                order.EndDate = order.StartDate.Value.AddDays(order.RentalDays);
            }
            else if (order.OrderType == "buy")
            {
                order.StartDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
                order.EndDate = order.StartDate;
            }

            if (inventory is not null)
            {
                if (order.OrderType == "buy")
                {
                    inventory.TotalQuantity = Math.Max(0, inventory.TotalQuantity - order.Quantity);
                    int quantityToReduce = order.Quantity;
                    
                    int fromReserved = Math.Min(inventory.ReservedQuantity, quantityToReduce);
                    inventory.ReservedQuantity -= fromReserved;
                    quantityToReduce -= fromReserved;
                    
                    if (quantityToReduce > 0)
                    {
                        int fromAvailable = Math.Min(inventory.AvailableQuantity, quantityToReduce);
                        inventory.AvailableQuantity -= fromAvailable;
                        quantityToReduce -= fromAvailable;
                    }
                    if (quantityToReduce > 0)
                    {
                        int fromRented = Math.Min(inventory.RentedQuantity, quantityToReduce);
                        inventory.RentedQuantity -= fromRented;
                        quantityToReduce -= fromRented;
                    }
                    if (quantityToReduce > 0)
                    {
                        int fromBlocked = Math.Min(inventory.BlockedQuantity, quantityToReduce);
                        inventory.BlockedQuantity -= fromBlocked;
                        quantityToReduce -= fromBlocked;
                    }
                }
                else
                {
                    inventory.ReservedQuantity = Math.Max(0, inventory.ReservedQuantity - order.Quantity);
                    inventory.RentedQuantity += order.Quantity;
                }

                await vendors.UpsertVendorInventoryAsync(inventory, cancellationToken);
                await vendors.AddVendorInventoryMovementAsync(
                    new VendorInventoryMovement
                    {
                        VendorInventoryId = inventory.Id,
                        MovementType = order.OrderType == "buy" ? "stock_removed" : "rented",
                        Quantity = order.Quantity,
                        ReferenceType = "customer_rental_order",
                        ReferenceId = order.Id,
                        Notes = $"Order {order.OrderNumber} moved to active by Admin",
                        EventAt = now,
                    },
                    cancellationToken);
            }

        }
        else if (target == "returned")
        {
            if (inventory is not null)
            {
                inventory.RentedQuantity = Math.Max(0, inventory.RentedQuantity - order.Quantity);
                inventory.AvailableQuantity += order.Quantity;
                await vendors.UpsertVendorInventoryAsync(inventory, cancellationToken);
                await vendors.AddVendorInventoryMovementAsync(
                    new VendorInventoryMovement
                    {
                        VendorInventoryId = inventory.Id,
                        MovementType = "returned",
                        Quantity = order.Quantity,
                        ReferenceType = "customer_rental_order",
                        ReferenceId = order.Id,
                        Notes = $"Order {order.OrderNumber} marked returned by Admin",
                        EventAt = now,
                    },
                    cancellationToken);
            }
            else
            {
                var productListing = await vendors.GetVendorProductListingByIdAsync(listing.VendorId, listing.ListingId, cancellationToken);
                if (productListing is not null)
                {
                    productListing.AvailableQuantity += order.Quantity;
                    await vendors.UpdateVendorProductListingAsync(productListing, cancellationToken);
                }
            }

            var assignedAssets = await customers.GetCustomerRentalOrderAssetsAsync(order.Id, cancellationToken);
            foreach (var orderAsset in assignedAssets)
            {
                var asset = await vendors.GetVendorProductAssetByIdAsync(orderAsset.VendorProductAssetId, cancellationToken);
                if (asset is not null)
                {
                    asset.Status = "available";
                    await vendors.UpdateVendorProductAssetAsync(asset, cancellationToken);
                }
            }
        }

        CustomerOrderReturn? openedReturn = null;
        if (target == "returned")
        {
            var opened = await OrderReturns.TryOpenAsync(customers, order, 0, null, cancellationToken);
            if (opened.IsFailure)
                return Result.Failure<AdminOrderDto>(opened.Errors[0]);
            openedReturn = opened.Value;
        }

        order.Status = target;
        CustomerOrderCancellationRefund? openedCancel = null;
        if (target is "cancelled" or "dispatch_failed")
        {
            var adminName = (await vendors.GetAdminUserByIdAsync(adminUserId, cancellationToken))?.FullName;
            var openedCancelResult = await OrderCancellationRefunds.TryOpenAsync(
                customers,
                order,
                target,
                CancellationActors.Admin,
                adminName,
                cancellationToken);
            if (openedCancelResult.IsFailure)
                return Result.Failure<AdminOrderDto>(openedCancelResult.Errors[0]);
            openedCancel = openedCancelResult.Value;
            var vendorMessage = target == "dispatch_failed"
                ? $"BlinksMed marked {order.OrderNumber} dispatch failed. This request is closed."
                : $"BlinksMed cancelled {order.OrderNumber}. This request is closed.";
            await DispatchOfferClosing.CloseForOrderAsync(
                customers,
                vendors,
                order.Id,
                order.OrderNumber,
                vendorMessage,
                cancellationToken);
        }

        // Admin marked delivered → close photo request + delete images from S3.
        if (target == "active")
        {
            await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
                customers, uploadStorage, order.Id, closedReason: "delivered", deletedBy: adminUserId, cancellationToken);
        }

        await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
        await customers.AddCustomerNotificationAsync(
            new CustomerNotification
            {
                Id = Guid.NewGuid(),
                CustomerId = order.CustomerId,
                RelatedOrderId = order.Id,
                NotificationType = "order_status_updated",
                Title = $"Order {order.OrderNumber} updated",
                Body = target switch
                {
                    "in_transit" => "Your order is now out for delivery.",
                    "active" => order.OrderType == "buy" ? "Your purchase is delivered." : "Your rental order has been delivered and is now active.",
                    "returned" => OrderReturns.CustomerMessage(openedReturn),
                    "cancelled" => AdminNotificationMessageBuilder.ClosedOrderCustomerBody(openedCancel, dispatchFailed: false),
                    "dispatch_failed" => AdminNotificationMessageBuilder.ClosedOrderCustomerBody(openedCancel, dispatchFailed: true),
                    _ => "Order status has been updated."
                },
            },
            cancellationToken);

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "ADMIN_UPDATE_ORDER_STATUS",
            EntityType = "CustomerRentalOrder",
            EntityId = order.Id,
            OldValue = System.Text.Json.JsonSerializer.Serialize(current),
            NewValue = System.Text.Json.JsonSerializer.Serialize(target),
            Notes = "Admin forcibly updated order status"
        };
        await vendors.AddAdminAuditLogAsync(auditLog, cancellationToken);

        await customers.SaveChangesAsync(cancellationToken);
        await vendors.SaveChangesAsync(cancellationToken);

        return await BuildOrderDto(customers, order.Id, cancellationToken);
    }

    private static async Task<Result<AdminOrderDto>> BuildOrderDto(ICustomerRepository customers, Guid orderId, CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderByIdAsync(orderId, cancellationToken);
        if (row is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var o = row.Order;
        var listing = row.Listing;
        
        return Result.Success(new AdminOrderDto(
            o.Id,
            o.OrderNumber,
            o.CustomerId,
            o.Customer?.FullName ?? "Customer",
            o.Customer?.Email ?? "customer@example.com",
            (o.Status == "dispatch_failed" || o.Status == "awaiting_vendor_acceptance") ? "Unassigned" : (listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor"),
            !string.IsNullOrEmpty(row.VariantDescription) 
                ? $"{listing?.ListingTitle ?? "Deleted Product"} ({row.VariantDescription})" 
                : (listing?.ListingTitle ?? "Deleted Product"),
            o.Status,
            o.OrderType,
            o.Quantity,
            o.RentalDays,
            o.TotalAmount,
            o.DepositAmount,
            o.VendorSubtotalAmount,
            o.CreatedOnUtc,
            o.StartDate,
            o.EndDate,
            row.ListingPrimaryImageUrl,
            o.IsExtended,
            DoctorId: row.Doctor?.Id,
            DoctorName: row.Doctor?.FullName,
            DoctorSpecialization: row.Doctor?.Specialization,
            HospitalId: null,
            HospitalName: null,
            HospitalCity: null,
            DoctorContactNumber: row.Doctor?.ContactNumber,
            DoctorUniqueCode: row.Doctor?.UniqueCode
        ));
    }
}

public sealed record AdminReassignVendorOrderCommand(string AdminId, Guid OrderId) : ICommand<AdminOrderDto>;

internal sealed class AdminReassignVendorOrderCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IVendorUploadStorageService uploadStorage,
    ISequentialDispatchService dispatch)
    : ICommandHandler<AdminReassignVendorOrderCommand, AdminOrderDto>
{
    public async Task<Result<AdminOrderDto>> Handle(AdminReassignVendorOrderCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));

        var orderRow = await customers.GetCustomerOrderByIdAsync(request.OrderId, cancellationToken);
        if (orderRow is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var order = orderRow.Order;
        
        if (order.Status != "dispatch_failed" && order.Status != "confirmed")
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_order_status", "Only dispatch_failed or confirmed orders can be reassigned.", ErrorCategory.Validation));

        var wasDispatchFailed = string.Equals(order.Status, "dispatch_failed", StringComparison.OrdinalIgnoreCase);
        var existingRefund = await customers.GetOrderCancellationRefundByOrderIdAsync(order.Id, cancellationToken);
        if (OrderCancellationRefunds.BlocksRedispatch(existingRefund))
            return Result.Failure<AdminOrderDto>(new Error(
                "admin.redispatch.refund_sent",
                "This payment was already refunded, so this product cannot be offered to a vendor again.",
                ErrorCategory.Validation));

        var oldVendorId = orderRow.Listing?.VendorId;
        // Reassignment ends the previous vendor fulfillment — hide/purge any photo request.
        await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
            customers, uploadStorage, order.Id, closedReason: "cancelled", deletedBy: adminUserId, cancellationToken);
        order.Status = "awaiting_vendor_acceptance";
        
        var agg = await customers.GetListingForCustomerAsync(order.VendorProductListingId, cancellationToken);
        if (agg is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.listing_not_found", "Original listing not found.", ErrorCategory.NotFound));

        var listingTitle = agg.ListingTitle ?? "Listing";
        var exclude = oldVendorId.HasValue ? new[] { oldVendorId.Value } : Array.Empty<Guid>();
        var started = await dispatch.StartWaveAsync(order, agg.ProductId, exclude, listingTitle, cancellationToken);

        if (!started)
        {
            order.Status = "dispatch_failed";
            await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
                customers, uploadStorage, order.Id, closedReason: "dispatch_failed", deletedBy: adminUserId, cancellationToken);
            await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
            var adminName = (await vendors.GetAdminUserByIdAsync(adminUserId, cancellationToken))?.FullName;
            await OrderCancellationRefunds.TryOpenAsync(
                customers,
                order,
                CancellationOutcomes.DispatchFailed,
                CancellationActors.Admin,
                adminName,
                cancellationToken);
            await dispatch.PersistAsync(cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            return Result.Failure<AdminOrderDto>(new Error("admin.reassign.no_vendor", "No other eligible vendors available right now.", ErrorCategory.Validation));
        }

        await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
        if (wasDispatchFailed
            && existingRefund is not null
            && string.Equals(existingRefund.Status, CancellationRefundStatuses.PendingReview, StringComparison.OrdinalIgnoreCase))
        {
            existingRefund.IsDeleted = true;
            existingRefund.DeletedAt = DateTimeOffset.UtcNow;
            existingRefund.ModifiedOnUtc = DateTime.UtcNow;
            await customers.UpdateOrderCancellationRefundAsync(existingRefund, cancellationToken);
        }
        
        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "ADMIN_REASSIGN_VENDOR",
            EntityType = "CustomerRentalOrder",
            EntityId = order.Id,
            Notes = "Admin reassigned order to new vendors."
        };
        await vendors.AddAdminAuditLogAsync(auditLog, cancellationToken);

        await dispatch.PersistAsync(cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);
        await vendors.SaveChangesAsync(cancellationToken);

        return await BuildOrderDto(customers, order.Id, cancellationToken);
    }
    
    private static async Task<Result<AdminOrderDto>> BuildOrderDto(ICustomerRepository customers, Guid orderId, CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderByIdAsync(orderId, cancellationToken);
        if (row is null) return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));
        var o = row.Order;
        var listing = row.Listing;
        return Result.Success(new AdminOrderDto(
            o.Id, o.OrderNumber, o.CustomerId, o.Customer?.FullName ?? "Customer", o.Customer?.Email ?? "customer@example.com",
            (o.Status == "dispatch_failed" || o.Status == "awaiting_vendor_acceptance") ? "Unassigned" : (listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor"),
            !string.IsNullOrEmpty(row.VariantDescription) 
                ? $"{listing?.ListingTitle ?? "Deleted Product"} ({row.VariantDescription})" 
                : (listing?.ListingTitle ?? "Deleted Product"),
            o.Status, o.OrderType, o.Quantity, o.RentalDays, o.TotalAmount, o.DepositAmount, o.VendorSubtotalAmount, o.CreatedOnUtc, o.StartDate, o.EndDate, row.ListingPrimaryImageUrl, o.IsExtended,
            DoctorId: row.Doctor?.Id, DoctorName: row.Doctor?.FullName, DoctorSpecialization: row.Doctor?.Specialization, HospitalId: null, HospitalName: null, HospitalCity: null, DoctorContactNumber: row.Doctor?.ContactNumber, DoctorUniqueCode: row.Doctor?.UniqueCode
        ));
    }
}

public sealed record AdminForceCancelRefundOrderCommand(string AdminId, Guid OrderId) : ICommand<AdminOrderDto>;

internal sealed class AdminForceCancelRefundOrderCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IVendorUploadStorageService uploadStorage)
    : ICommandHandler<AdminForceCancelRefundOrderCommand, AdminOrderDto>
{
    public async Task<Result<AdminOrderDto>> Handle(AdminForceCancelRefundOrderCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));

        var row = await customers.GetCustomerOrderByIdAsync(request.OrderId, cancellationToken);
        if (row is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var o = row.Order;
        if (string.Equals(o.Status, "dispatch_failed", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<AdminOrderDto>(new Error(
                "admin.dispatch_failed_stays",
                "Dispatch failed stays dispatch failed. Refund the payment from the cancellation card.",
                ErrorCategory.Validation));

        if (o.Status == "cancelled" || o.Status == "returned")
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_order_status", "Order is already cancelled or returned.", ErrorCategory.Validation));

        o.Status = "cancelled";
        o.RecordCancellation(CancellationActors.Admin, OrderCancelReasons.AdminCancelled);
        await DispatchOfferClosing.CloseForOrderAsync(
            customers,
            vendors,
            o.Id,
            o.OrderNumber,
            $"BlinksMed cancelled {o.OrderNumber}. This request is closed.",
            cancellationToken);
        await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
            customers, uploadStorage, o.Id, closedReason: "cancelled", deletedBy: adminUserId, cancellationToken);
        await customers.UpdateCustomerRentalOrderAsync(o, cancellationToken);
        var cancellingAdmin = await vendors.GetAdminUserByIdAsync(adminUserId, cancellationToken);
        var openedCancel = await OrderCancellationRefunds.TryOpenAsync(
            customers,
            o,
            CancellationOutcomes.Cancelled,
            CancellationActors.Admin,
            cancellingAdmin?.FullName,
            cancellationToken);
        if (openedCancel.IsSuccess && openedCancel.Value is not null)
        {
            await customers.AddCustomerNotificationAsync(
                new CustomerNotification
                {
                    Id = Guid.NewGuid(),
                    CustomerId = o.CustomerId,
                    RelatedOrderId = o.Id,
                    NotificationType = "order_status_updated",
                    Title = $"Order {o.OrderNumber} cancelled",
                    Body = AdminNotificationMessageBuilder.ClosedOrderCustomerBody(openedCancel.Value, dispatchFailed: false),
                },
                cancellationToken);
        }

        var auditLog = new AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "ADMIN_FORCE_CANCEL_REFUND",
            EntityType = "CustomerRentalOrder",
            EntityId = o.Id,
            Notes = "Admin force cancelled the order and initiated refund."
        };
        await vendors.AddAdminAuditLogAsync(auditLog, cancellationToken);

        await customers.SaveChangesAsync(cancellationToken);
        await vendors.SaveChangesAsync(cancellationToken);

        return await BuildOrderDto(customers, o.Id, cancellationToken);
    }
    
    private static async Task<Result<AdminOrderDto>> BuildOrderDto(ICustomerRepository customers, Guid orderId, CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderByIdAsync(orderId, cancellationToken);
        if (row is null) return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));
        var o = row.Order;
        var listing = row.Listing;
        return Result.Success(new AdminOrderDto(
            o.Id, o.OrderNumber, o.CustomerId, o.Customer?.FullName ?? "Customer", o.Customer?.Email ?? "customer@example.com",
            (o.Status == "dispatch_failed" || o.Status == "awaiting_vendor_acceptance") ? "Unassigned" : (listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor"),
            !string.IsNullOrEmpty(row.VariantDescription) 
                ? $"{listing?.ListingTitle ?? "Deleted Product"} ({row.VariantDescription})" 
                : (listing?.ListingTitle ?? "Deleted Product"),
            o.Status, o.OrderType, o.Quantity, o.RentalDays, o.TotalAmount, o.DepositAmount, o.VendorSubtotalAmount, o.CreatedOnUtc, o.StartDate, o.EndDate, row.ListingPrimaryImageUrl, o.IsExtended,
            DoctorId: row.Doctor?.Id, DoctorName: row.Doctor?.FullName, DoctorSpecialization: row.Doctor?.Specialization, HospitalId: null, HospitalName: null, HospitalCity: null, DoctorContactNumber: row.Doctor?.ContactNumber, DoctorUniqueCode: row.Doctor?.UniqueCode
        ));
    }
}

public sealed record AdminRestartOrderDispatchCommand(string AdminId, Guid OrderId, Guid? VendorId = null) : ICommand<AdminOrderDto>;

public sealed record AdminEligibleVendorDto(
    Guid VendorId,
    Guid ListingId,
    string VendorName,
    int AvailableQuantity,
    decimal DistanceKm);

public sealed record GetAdminOrderEligibleVendorsQuery(Guid OrderId) : IQuery<List<AdminEligibleVendorDto>>;

public sealed record GetAdminListingEligibleVendorsQuery(
    Guid ListingId,
    Guid CustomerId,
    Guid? CustomerAddressId,
    int Quantity,
    Guid? ProductVariantId,
    string DeliveryOption) : IQuery<List<AdminEligibleVendorDto>>;

internal sealed class AdminRestartOrderDispatchCommandHandler(
    ICustomerRepository customers,
    IVendorOnboardingRepository vendors,
    IVendorUploadStorageService uploadStorage,
    ISequentialDispatchService dispatch)
    : ICommandHandler<AdminRestartOrderDispatchCommand, AdminOrderDto>
{
    public async Task<Result<AdminOrderDto>> Handle(AdminRestartOrderDispatchCommand request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.AdminId, out var adminUserId))
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_id", "Admin user id must be a valid UUID.", ErrorCategory.Validation));

        var orderRow = await customers.GetCustomerOrderByIdAsync(request.OrderId, cancellationToken);
        if (orderRow is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var order = orderRow.Order;
        
        if (order.Status != "dispatch_failed")
            return Result.Failure<AdminOrderDto>(new Error("admin.invalid_order_status", "Only dispatch_failed orders can be restarted.", ErrorCategory.Validation));

        var existingRefund = await customers.GetOrderCancellationRefundByOrderIdAsync(order.Id, cancellationToken);
        if (OrderCancellationRefunds.BlocksRedispatch(existingRefund))
            return Result.Failure<AdminOrderDto>(new Error(
                "admin.redispatch.refund_sent",
                "This payment was already refunded, so this product cannot be offered to a vendor again.",
                ErrorCategory.Validation));

        order.Status = "awaiting_vendor_acceptance";
        order.PreferredVendorId = request.VendorId is Guid chosenVendorId && chosenVendorId != Guid.Empty
            ? chosenVendorId
            : null;
        
        var agg = await customers.GetListingForCustomerAsync(order.VendorProductListingId, cancellationToken);
        if (agg is null)
            return Result.Failure<AdminOrderDto>(new Error("customers.listing_not_found", "Original listing not found.", ErrorCategory.NotFound));

        var listingTitle = agg.ListingTitle ?? "Listing";
        if (order.ProductVariantId.HasValue)
        {
            var reprocessVariant = agg.Variants.FirstOrDefault(v => v.Id == order.ProductVariantId.Value.ToString());
            if (reprocessVariant != null)
            {
                listingTitle += $" ({Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(reprocessVariant.SizeValue, reprocessVariant.SizeUnit)})";
            }
        }

        if (order.PreferredVendorId is Guid assignedVendorId)
        {
            var eligible = await dispatch.ListEligibleVendorsAsync(order, agg.ProductId, cancellationToken);
            if (eligible.All(x => x.VendorId != assignedVendorId))
            {
                order.Status = "dispatch_failed";
                await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
                return Result.Failure<AdminOrderDto>(new Error(
                    "admin.assign.vendor_ineligible",
                    "That vendor cannot take this order. Check stock, listing status, and delivery range.",
                    ErrorCategory.Validation));
            }
        }

        var started = await dispatch.StartWaveAsync(order, agg.ProductId, [], listingTitle, cancellationToken);
        if (!started)
        {
            order.Status = "dispatch_failed";
            await CustomerOrderImageLifecycle.CloseAndPurgeForOrderAsync(
                customers, uploadStorage, order.Id, closedReason: "dispatch_failed", deletedBy: adminUserId, cancellationToken);
            await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
            var adminName = (await vendors.GetAdminUserByIdAsync(adminUserId, cancellationToken))?.FullName;
            await OrderCancellationRefunds.TryOpenAsync(
                customers,
                order,
                CancellationOutcomes.DispatchFailed,
                CancellationActors.Admin,
                adminName,
                cancellationToken);
            await dispatch.PersistAsync(cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            return Result.Failure<AdminOrderDto>(new Error("admin.restart.no_vendor", "Cannot restart dispatch: No eligible vendors found with sufficient stock or within delivery range.", ErrorCategory.Validation));
        }

        await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
        if (existingRefund is not null
            && string.Equals(existingRefund.Status, CancellationRefundStatuses.PendingReview, StringComparison.OrdinalIgnoreCase))
        {
            existingRefund.IsDeleted = true;
            existingRefund.DeletedAt = DateTimeOffset.UtcNow;
            existingRefund.ModifiedOnUtc = DateTime.UtcNow;
            await customers.UpdateOrderCancellationRefundAsync(existingRefund, cancellationToken);
        }
        
        await customers.AddCustomerNotificationAsync(
            new Prilixor.VendorPortal.Domain.Customers.CustomerNotification
            {
                Id = Guid.NewGuid(),
                CustomerId = order.CustomerId,
                Title = $"Order {order.OrderNumber} is being re-processed",
                Body = $"We are re-processing your {order.OrderType} request for \"{listingTitle}\".",
                NotificationType = "order_pending",
                RelatedOrderId = order.Id,
            },
            cancellationToken);
        
        var auditLog = new Prilixor.VendorPortal.Domain.Vendors.AdminAuditLog
        {
            AdminId = adminUserId,
            ActionType = "ADMIN_RESTART_DISPATCH",
            EntityType = "CustomerRentalOrder",
            EntityId = order.Id,
            Notes = order.PreferredVendorId.HasValue
                ? $"Admin offered the order to vendor {order.PreferredVendorId}."
                : "Admin restarted sequential dispatch to the nearest eligible vendor."
        };
        await vendors.AddAdminAuditLogAsync(auditLog, cancellationToken);

        await dispatch.PersistAsync(cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);
        await vendors.SaveChangesAsync(cancellationToken);

        return await BuildOrderDto(customers, order.Id, cancellationToken);
    }
    
    private static async Task<Result<AdminOrderDto>> BuildOrderDto(ICustomerRepository customers, Guid orderId, CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderByIdAsync(orderId, cancellationToken);
        if (row is null) return Result.Failure<AdminOrderDto>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));
        var o = row.Order;
        var listing = row.Listing;
        return Result.Success(new AdminOrderDto(
            o.Id, o.OrderNumber, o.CustomerId, o.Customer?.FullName ?? "Customer", o.Customer?.Email ?? "customer@example.com",
            (o.Status == "dispatch_failed" || o.Status == "awaiting_vendor_acceptance") ? "Unassigned" : (listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor"),
            !string.IsNullOrEmpty(row.VariantDescription) 
                ? $"{listing?.ListingTitle ?? "Deleted Product"} ({row.VariantDescription})" 
                : (listing?.ListingTitle ?? "Deleted Product"),
            o.Status, o.OrderType, o.Quantity, o.RentalDays, o.TotalAmount, o.DepositAmount, o.VendorSubtotalAmount, o.CreatedOnUtc, o.StartDate, o.EndDate, row.ListingPrimaryImageUrl, o.IsExtended,
            DoctorId: row.Doctor?.Id, DoctorName: row.Doctor?.FullName, DoctorSpecialization: row.Doctor?.Specialization, HospitalId: null, HospitalName: null, HospitalCity: null, DoctorContactNumber: row.Doctor?.ContactNumber, DoctorUniqueCode: row.Doctor?.UniqueCode
        ));
    }
}

public sealed record AdminPendingContinuationDto(
    Guid ExtensionId,
    Guid OrderId,
    string OrderNumber,
    string CustomerName,
    string VendorName,
    string ListingTitle,
    decimal TotalAmount,
    DateTime CreatedOnUtc,
    string Type
);

public sealed record GetAdminAllPendingContinuationsQuery() : IQuery<List<AdminPendingContinuationDto>>;

internal sealed class GetAdminAllPendingContinuationsQueryHandler(
    ICustomerRepository customers,
    IOptions<CustomerPricingOptions> pricingOptions)
    : IQueryHandler<GetAdminAllPendingContinuationsQuery, List<AdminPendingContinuationDto>>
{
    public async Task<Result<List<AdminPendingContinuationDto>>> Handle(GetAdminAllPendingContinuationsQuery request, CancellationToken cancellationToken)
    {
        await PendingExtensionMerger.MergeAllVisibleDuplicatesAsync(customers, pricingOptions.Value, cancellationToken);
        var continuations = await customers.GetAllPendingContinuationsForAdminAsync(cancellationToken);

        var list = continuations.Select(c => new AdminPendingContinuationDto(
            c.Id,
            c.CustomerRentalOrderId,
            c.OrderNumber,
            c.CustomerName,
            c.VendorName,
            c.ListingTitle,
            c.TotalAmount,
            c.CreatedOnUtc.UtcDateTime,
            c.Type
        )).ToList();

        return Result.Success(list);
    }
}

public sealed class AdminPendingContinuationListResult
{
    public List<AdminPendingContinuationDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}

public sealed record GetAdminPendingContinuationListQuery(
    int Page = 1,
    int PageSize = 8) : IQuery<AdminPendingContinuationListResult>;

public sealed class GetAdminPendingContinuationListQueryValidator : AbstractValidator<GetAdminPendingContinuationListQuery>
{
    public GetAdminPendingContinuationListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

internal sealed class GetAdminPendingContinuationListQueryHandler(
    ICustomerRepository customers,
    IOptions<CustomerPricingOptions> pricingOptions)
    : IQueryHandler<GetAdminPendingContinuationListQuery, AdminPendingContinuationListResult>
{
    public async Task<Result<AdminPendingContinuationListResult>> Handle(
        GetAdminPendingContinuationListQuery request,
        CancellationToken cancellationToken)
    {
        await PendingExtensionMerger.MergeAllVisibleDuplicatesAsync(customers, pricingOptions.Value, cancellationToken);
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var (items, totalCount) = await customers.SearchPendingContinuationsForAdminPagedAsync(
            page, pageSize, cancellationToken);

        return Result.Success(new AdminPendingContinuationListResult
        {
            Items = items.Select(c => new AdminPendingContinuationDto(
                c.Id,
                c.CustomerRentalOrderId,
                c.OrderNumber,
                c.CustomerName,
                c.VendorName,
                c.ListingTitle,
                c.TotalAmount,
                c.CreatedOnUtc.UtcDateTime,
                c.Type)).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
        });
    }
}

internal static class AdminEligibleVendorMapper
{
    public static async Task<List<AdminEligibleVendorDto>> MapAsync(
        ICustomerRepository customers,
        ISequentialDispatchService dispatch,
        CustomerRentalOrder order,
        Guid productId,
        CancellationToken cancellationToken)
    {
        var ranked = await dispatch.ListEligibleVendorsAsync(order, productId, cancellationToken);
        var listings = await customers.GetCandidateListingsByProductIdAsync(productId, cancellationToken);
        var names = listings
            .GroupBy(x => x.VendorId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.VendorBusinessName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Vendor");

        return ranked.Select(x => new AdminEligibleVendorDto(
            x.VendorId,
            x.ListingId,
            names.TryGetValue(x.VendorId, out var name) ? name : "Vendor",
            x.InventoryAvailable,
            x.DistanceKm)).ToList();
    }
}

internal sealed class GetAdminOrderEligibleVendorsQueryHandler(
    ICustomerRepository customers,
    ISequentialDispatchService dispatch)
    : IQueryHandler<GetAdminOrderEligibleVendorsQuery, List<AdminEligibleVendorDto>>
{
    public async Task<Result<List<AdminEligibleVendorDto>>> Handle(
        GetAdminOrderEligibleVendorsQuery request,
        CancellationToken cancellationToken)
    {
        var row = await customers.GetCustomerOrderByIdAsync(request.OrderId, cancellationToken);
        if (row is null)
            return Result.Failure<List<AdminEligibleVendorDto>>(new Error("customers.order_not_found", "Order not found.", ErrorCategory.NotFound));

        var listing = await customers.GetListingForCustomerAsync(row.Order.VendorProductListingId, cancellationToken);
        if (listing is null)
            return Result.Failure<List<AdminEligibleVendorDto>>(new Error("customers.listing_not_found", "Original listing not found.", ErrorCategory.NotFound));

        var vendors = await AdminEligibleVendorMapper.MapAsync(
            customers, dispatch, row.Order, listing.ProductId, cancellationToken);
        return Result.Success(vendors);
    }
}

internal sealed class GetAdminListingEligibleVendorsQueryHandler(
    ICustomerRepository customers,
    ISequentialDispatchService dispatch)
    : IQueryHandler<GetAdminListingEligibleVendorsQuery, List<AdminEligibleVendorDto>>
{
    public async Task<Result<List<AdminEligibleVendorDto>>> Handle(
        GetAdminListingEligibleVendorsQuery request,
        CancellationToken cancellationToken)
    {
        var listing = await customers.GetListingForCustomerAsync(request.ListingId, cancellationToken);
        if (listing is null)
            return Result.Failure<List<AdminEligibleVendorDto>>(new Error("customers.listing_not_found", "Listing not found.", ErrorCategory.NotFound));

        var order = new CustomerRentalOrder
        {
            CustomerId = request.CustomerId,
            VendorProductListingId = request.ListingId,
            CustomerAddressId = request.CustomerAddressId,
            Quantity = Math.Max(1, request.Quantity),
            ProductVariantId = request.ProductVariantId,
            DeliveryOption = string.IsNullOrWhiteSpace(request.DeliveryOption) ? "standard" : request.DeliveryOption,
            PlacedByAdminId = Guid.Empty,
            OrderNumber = "preview",
        };

        var vendors = await AdminEligibleVendorMapper.MapAsync(
            customers, dispatch, order, listing.ProductId, cancellationToken);
        return Result.Success(vendors);
    }
}
