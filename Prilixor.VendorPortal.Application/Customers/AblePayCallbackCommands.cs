using System.Globalization;
using MediatR;
using Microsoft.Extensions.Logging;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Payments;
using Prilixor.VendorPortal.Application.Services;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.Application.Customers;

public sealed record AblePayCallbackOutcome(bool Paid, string? OrderId, string? Source = null);

public sealed record ProcessAblePayCallbackCommand(IReadOnlyDictionary<string, string> Fields)
    : ICommand<AblePayCallbackOutcome>;

internal sealed class ProcessAblePayCallbackCommandHandler(
    ICustomerRepository customers,
    IDiscountCodeRepository discountCodes,
    ISequentialDispatchService dispatch,
    IAblePayPaymentService ablePay,
    IMediator mediator,
    IEmailService email,
    CustomerSmsNotifier customerSms,
    ILogger<ProcessAblePayCallbackCommandHandler> logger) : ICommandHandler<ProcessAblePayCallbackCommand, AblePayCallbackOutcome>
{
    public async Task<Result<AblePayCallbackOutcome>> Handle(
        ProcessAblePayCallbackCommand request,
        CancellationToken cancellationToken)
    {
        if (!ablePay.CanVerifyCallbacks)
        {
            return Result.Failure<AblePayCallbackOutcome>(new Error(
                "payments.ablepay_not_configured",
                "AblePay salt is not configured.",
                ErrorCategory.Validation));
        }

        if (!ablePay.VerifyCallback(request.Fields))
        {
            logger.LogWarning("AblePay callback hash did not match.");
            return Result.Failure<AblePayCallbackOutcome>(new Error(
                "payments.ablepay_invalid_hash",
                "AblePay callback hash did not match.",
                ErrorCategory.Validation));
        }

        if (!AblePayHash.TryGet(request.Fields, "order_id", out var orderId))
        {
            return Result.Failure<AblePayCallbackOutcome>(new Error(
                "payments.ablepay_order_missing",
                "AblePay callback did not include an order id.",
                ErrorCategory.Validation));
        }

        var session = await customers.GetCheckoutSessionByAblePayOrderIdAsync(orderId, cancellationToken);
        if (session is null)
        {
            logger.LogWarning("AblePay callback for unknown order {OrderId}", orderId);
            return Result.Success(new AblePayCallbackOutcome(false, orderId));
        }

        RememberResult(session, request.Fields);

        var success = AblePayHash.TryGet(request.Fields, "response_code", out var code) && code == "0";
        if (!success)
        {
            await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            return Result.Success(new AblePayCallbackOutcome(false, orderId, session.Source));
        }

        if (!TryAmount(request.Fields, out var paidAmount) || Math.Abs(paidAmount - session.Amount) > 0.01m)
        {
            logger.LogWarning(
                "AblePay amount {PaidAmount} did not match session {SessionId} amount {SessionAmount}",
                request.Fields.TryGetValue("amount", out var raw) ? raw : "",
                session.Id,
                session.Amount);
            await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            return Result.Failure<AblePayCallbackOutcome>(new Error(
                "payments.ablepay_amount_mismatch",
                "AblePay amount did not match the checkout session.",
                ErrorCategory.Validation));
        }

        if (string.Equals(session.Status, CheckoutSessionStatuses.Paid, StringComparison.OrdinalIgnoreCase))
        {
            await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            return Result.Success(new AblePayCallbackOutcome(true, orderId, session.Source));
        }

        if (string.Equals(session.Source, CheckoutSessionSources.RentalExtension, StringComparison.OrdinalIgnoreCase))
        {
            var applied = await ExtensionPaymentActivator.ApplyAsync(
                customers, mediator, email, logger, session, razorpayPaymentId: null, cancellationToken);
            if (!applied.IsSuccess)
            {
                return Result.Failure<AblePayCallbackOutcome>(applied.Errors);
            }

            return Result.Success(new AblePayCallbackOutcome(true, orderId, session.Source));
        }

        await CheckoutPaymentActivator.MarkPaidAndDispatchAsync(
            customers,
            discountCodes,
            dispatch,
            email,
            customerSms,
            logger,
            session,
            razorpayPaymentId: null,
            cancellationToken);

        return Result.Success(new AblePayCallbackOutcome(true, orderId, session.Source));
    }

    private static void RememberResult(CustomerCheckoutSession session, IReadOnlyDictionary<string, string> fields)
    {
        session.PaymentProvider = PaymentProviders.AblePay;
        if (AblePayHash.TryGet(fields, "transaction_id", out var transactionId))
            session.AblePayTransactionId = transactionId;
        if (AblePayHash.TryGet(fields, "response_code", out var responseCode))
            session.AblePayResponseCode = responseCode;
        if (AblePayHash.TryGet(fields, "response_message", out var responseMessage))
            session.AblePayResponseMessage = Trim(responseMessage, 255);
        if (AblePayHash.TryGet(fields, "payment_mode", out var paymentMode))
            session.AblePayPaymentMode = Trim(paymentMode, 40);
        if (AblePayHash.TryGet(fields, "payment_channel", out var paymentChannel))
            session.AblePayPaymentChannel = Trim(paymentChannel, 40);
        session.ModifiedOnUtc = DateTime.UtcNow;
    }

    private static bool TryAmount(IReadOnlyDictionary<string, string> fields, out decimal amount)
    {
        amount = 0m;
        return AblePayHash.TryGet(fields, "amount", out var text)
            && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
