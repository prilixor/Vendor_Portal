namespace Prilixor.VendorPortal.Application.Abstractions;

public sealed record AblePayCustomer(
    string Name,
    string Email,
    string Phone,
    string City,
    string ZipCode,
    string? AddressLine1 = null,
    string? State = null,
    string Country = "IND");

public sealed record AblePayCreatePaymentRequest(
    string OrderId,
    decimal Amount,
    string Description,
    AblePayCustomer Customer,
    string ReturnUrl,
    string? ReturnUrlFailure = null,
    string? ReturnUrlCancel = null);

public sealed record AblePayPaymentUrl(string Url, string Uuid, string OrderId, string? ExpiresAt);

public sealed record AblePayRefundRequest(
    string TransactionId,
    string MerchantRefundId,
    decimal Amount,
    string Description);

public sealed record AblePayRefundResult(bool Accepted, string? RefundId, string? Message);

public sealed record AblePayPaymentStatus(
    string? OrderId,
    string? TransactionId,
    string? ResponseCode,
    string? ResponseMessage,
    bool Success);

public interface IAblePayPaymentService
{
    bool IsConfigured { get; }

    bool CanVerifyCallbacks { get; }

    /// <summary>TEST unless the merchant options explicitly say LIVE.</summary>
    string Mode { get; }

    Task<AblePayPaymentUrl> CreatePaymentUrlAsync(
        AblePayCreatePaymentRequest request,
        CancellationToken cancellationToken);

    Task<AblePayPaymentStatus> GetPaymentStatusAsync(
        string orderId,
        CancellationToken cancellationToken);

    Task<AblePayRefundResult> RefundAsync(
        AblePayRefundRequest request,
        CancellationToken cancellationToken);

    bool VerifyCallback(IReadOnlyDictionary<string, string> fields);
}
