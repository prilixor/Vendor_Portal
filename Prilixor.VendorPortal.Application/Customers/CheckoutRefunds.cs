using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.Application.Customers;

/// <summary>
/// Sends a refund back through the gateway that captured the payment.
/// Older Razorpay payments stay on Razorpay. AblePay payments use the AblePay transaction id.
/// </summary>
internal static class CheckoutRefunds
{
    public static bool IsAblePay(CustomerCheckoutSession session) =>
        string.Equals(session.PaymentProvider, PaymentProviders.AblePay, StringComparison.OrdinalIgnoreCase);

    public static string? PaymentId(CustomerCheckoutSession session) =>
        IsAblePay(session) ? session.AblePayTransactionId : session.RazorpayPaymentId;

    public static async Task<string> RefundAsync(
        IAblePayPaymentService ablePay,
        string transactionId,
        decimal amount,
        string description,
        CancellationToken cancellationToken)
    {
        if (!ablePay.IsConfigured)
            throw new InvalidOperationException("AblePay is not configured.");
        if (string.IsNullOrWhiteSpace(transactionId))
            throw new InvalidOperationException("AblePay transaction id is missing.");

        var merchantRefundId = "RF" + Guid.NewGuid().ToString("N")[..28];
        var result = await ablePay.RefundAsync(
            new AblePayRefundRequest(transactionId.Trim(), merchantRefundId, amount, description),
            cancellationToken);
        if (!result.Accepted || string.IsNullOrWhiteSpace(result.RefundId))
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(result.Message) ? "AblePay refund was rejected." : result.Message);
        }

        return result.RefundId;
    }
}
