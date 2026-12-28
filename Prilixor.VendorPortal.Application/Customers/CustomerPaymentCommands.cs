using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Prilixor.Shared.Abstractions.CQRS;
using Prilixor.Shared.Models;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Services;
using Prilixor.VendorPortal.Domain.Customers;
using Prilixor.VendorPortal.Domain.Options;

namespace Prilixor.VendorPortal.Application.Customers;

public sealed record CustomerCheckoutDto(
    Guid CheckoutSessionId,
    string RazorpayKeyId,
    string? RazorpayOrderId,
    decimal Amount,
    string Currency,
    string? PaymentLinkUrl,
    List<CustomerOrderDto> Orders,
    List<FailedCustomerOrderLineDto> FailedLines);

public sealed record CreateCustomerCheckoutCommand(
    Guid CustomerId,
    Guid? CustomerAddressId,
    string DeliveryOption,
    IReadOnlyList<CartLineRequest> Lines,
    string Source,
    Guid? PlacedByAdminId = null,
    bool AcceptedLegal = false,
    bool AcceptedPrescriptionLegal = false,
    string? IpAddress = null,
    string? UserAgent = null,
    string? DiscountCode = null) : ICommand<CustomerCheckoutDto>;

public sealed class CreateCustomerCheckoutCommandValidator : AbstractValidator<CreateCustomerCheckoutCommand>
{
    public CreateCustomerCheckoutCommandValidator()
    {
        RuleFor(x => x.DeliveryOption).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Lines).NotEmpty();
        RuleFor(x => x.Source).NotEmpty();
    }
}

internal sealed class CreateCustomerCheckoutCommandHandler(
    IMediator mediator,
    ICustomerRepository customers,
    IDiscountCodeRepository discountCodes,
    IRazorpayPaymentService razorpay,
    IAblePayPaymentService ablePay,
    IEmailService email,
    IConfiguration configuration,
    ILogger<CreateCustomerCheckoutCommandHandler> logger) : ICommandHandler<CreateCustomerCheckoutCommand, CustomerCheckoutDto>
{
    public async Task<Result<CustomerCheckoutDto>> Handle(CreateCustomerCheckoutCommand request, CancellationToken cancellationToken)
    {
        if (!ablePay.IsConfigured && !razorpay.IsConfigured)
        {
            return Result.Failure<CustomerCheckoutDto>(new Error(
                "payments.razorpay_not_configured",
                "Payment gateway is not configured. Contact support.",
                ErrorCategory.Validation));
        }

        await discountCodes.ReleaseOpenReservationsAsync(request.CustomerId, cancellationToken);

        var placeResult = await mediator.Send(new PlaceCustomerOrdersCommand(
            request.CustomerId,
            request.CustomerAddressId,
            request.DeliveryOption,
            request.Lines,
            request.PlacedByAdminId,
            request.AcceptedLegal,
            request.AcceptedPrescriptionLegal,
            request.Source,
            request.IpAddress,
            request.UserAgent,
            AwaitPayment: true,
            DiscountCode: request.DiscountCode), cancellationToken);

        if (!placeResult.IsSuccess)
            return Result.Failure<CustomerCheckoutDto>(placeResult.Errors);

        var placed = placeResult.Value.PlacedOrders;
        var failed = placeResult.Value.FailedLines;
        if (placed.Count == 0)
        {
            var first = failed.FirstOrDefault();
            return Result.Failure<CustomerCheckoutDto>(new Error(
                first?.ReasonCode ?? "customers.checkout_failed",
                first?.Message ?? "No items could be checked out.",
                ErrorCategory.Validation));
        }

        var amount = placed.Sum(o => o.TotalAmount);
        var amountPaise = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
        if (amountPaise < 100)
        {
            return Result.Failure<CustomerCheckoutDto>(new Error(
                "payments.amount_too_small",
                "Order total is too small to charge.",
                ErrorCategory.Validation));
        }

        var customer = await customers.GetCustomerByIdAsync(request.CustomerId, cancellationToken);
        if (customer is null)
            return Result.Failure<CustomerCheckoutDto>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        var sessionId = Guid.NewGuid();
        // Razorpay receipt max length is 40; chk_ + Guid "N" is 36 chars.
        var receipt = $"chk_{sessionId:N}";
        var session = new CustomerCheckoutSession
        {
            Id = sessionId,
            CustomerId = request.CustomerId,
            Source = request.Source,
            Status = CheckoutSessionStatuses.Created,
            Amount = amount,
            Currency = "INR",
            Receipt = receipt,
            PlacedByAdminId = request.PlacedByAdminId,
            DiscountCode = placed.Select(o => o.DiscountCode).FirstOrDefault(code => !string.IsNullOrWhiteSpace(code)),
            DiscountAmount = placed.Sum(o => o.DiscountAmount),
        };
        if (session.DiscountCode is not null)
        {
            var code = await discountCodes.GetByCodeAsync(session.DiscountCode, cancellationToken);
            session.DiscountCodeId = code?.Id;
        }

        await customers.AddCheckoutSessionAsync(session, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);

        foreach (var orderDto in placed)
        {
            var order = await customers.GetCustomerOrderEntityByIdAsync(orderDto.Id, cancellationToken);
            if (order is null)
                continue;

            order.CheckoutSessionId = sessionId;
            await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
            await customers.AddCheckoutSessionOrderAsync(new CustomerCheckoutSessionOrder
            {
                CheckoutSessionId = sessionId,
                CustomerRentalOrderId = order.Id,
            }, cancellationToken);
        }

        await customers.SaveChangesAsync(cancellationToken);

        if (session.DiscountCodeId is Guid discountCodeId && session.DiscountAmount > 0m)
        {
            var reserved = await discountCodes.ReserveAsync(
                sessionId,
                request.CustomerId,
                discountCodeId,
                session.DiscountAmount,
                cancellationToken);
            if (!reserved.IsSuccess)
            {
                session.Status = CheckoutSessionStatuses.Failed;
                await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
                await CancelFailedCheckoutDraftsAsync(request.CustomerId, placed, cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
                return Result.Failure<CustomerCheckoutDto>(reserved.Errors);
            }
        }

        var notes = new Dictionary<string, string>
        {
            ["checkout_session_id"] = sessionId.ToString(),
            ["customer_id"] = request.CustomerId.ToString(),
        };

        try
        {
            if (ablePay.IsConfigured)
            {
                Guid? addressId = request.CustomerAddressId;
                if (addressId is null)
                {
                    var firstOrder = await customers.GetCustomerOrderEntityByIdAsync(placed[0].Id, cancellationToken);
                    addressId = firstOrder?.CustomerAddressId;
                }

                var started = await AblePayCheckoutStart.CreateAsync(
                    ablePay,
                    customers,
                    configuration,
                    session,
                    addressId,
                    $"BlinksMed order payment ({placed.Count} item(s))",
                    cancellationToken);
                if (!started.IsSuccess)
                {
                    session.Status = CheckoutSessionStatuses.Failed;
                    await discountCodes.ReleaseBySessionAsync(sessionId, cancellationToken);
                    await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
                    await CancelFailedCheckoutDraftsAsync(request.CustomerId, placed, cancellationToken);
                    await customers.SaveChangesAsync(cancellationToken);
                    return Result.Failure<CustomerCheckoutDto>(started.Errors);
                }

                await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);

                if (string.Equals(request.Source, CheckoutSessionSources.AdminPaymentLink, StringComparison.OrdinalIgnoreCase))
                {
                    await PaymentInvoiceMailer.SendPaymentLinkAsync(
                        email,
                        logger,
                        customer,
                        session.PaymentLinkUrl!,
                        amount,
                        placed,
                        cancellationToken);
                }

                return Result.Success(new CustomerCheckoutDto(
                    sessionId,
                    string.Empty,
                    null,
                    amount,
                    "INR",
                    session.PaymentLinkUrl,
                    placed,
                    failed));
            }

            if (string.Equals(request.Source, CheckoutSessionSources.AdminPaymentLink, StringComparison.OrdinalIgnoreCase))
            {
                var frontend = (configuration["FrontendUrl"] ?? "https://blinksmed.com").Trim().TrimEnd('/');
                var callbackUrl = $"{frontend}/customer/orders";
                var referenceId = sessionId.ToString("N");
                if (referenceId.Length > 40)
                    referenceId = referenceId[..40];

                var link = await razorpay.CreatePaymentLinkAsync(
                    amountPaise,
                    "INR",
                    $"BlinksMed order payment ({placed.Count} item(s))",
                    customer.FullName,
                    customer.Email,
                    customer.Phone,
                    referenceId,
                    callbackUrl,
                    notes,
                    cancellationToken);

                session.RazorpayPaymentLinkId = link.PaymentLinkId;
                session.PaymentLinkUrl = link.ShortUrl;
                if (!string.IsNullOrWhiteSpace(link.OrderId))
                    session.RazorpayOrderId = link.OrderId;

                await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);

                await PaymentInvoiceMailer.SendPaymentLinkAsync(
                    email,
                    logger,
                    customer,
                    link.ShortUrl,
                    amount,
                    placed,
                    cancellationToken);

                return Result.Success(new CustomerCheckoutDto(
                    sessionId,
                    razorpay.KeyId,
                    session.RazorpayOrderId,
                    amount,
                    "INR",
                    link.ShortUrl,
                    placed,
                    failed));
            }

            var rzOrder = await razorpay.CreateOrderAsync(amountPaise, "INR", receipt, notes, cancellationToken);
            session.RazorpayOrderId = rzOrder.OrderId;
            await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);

            return Result.Success(new CustomerCheckoutDto(
                sessionId,
                razorpay.KeyId,
                rzOrder.OrderId,
                amount,
                "INR",
                null,
                placed,
                failed));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create checkout payment for session {SessionId}", sessionId);
            session.Status = CheckoutSessionStatuses.Failed;
            await discountCodes.ReleaseBySessionAsync(sessionId, cancellationToken);
            await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
            await CancelFailedCheckoutDraftsAsync(request.CustomerId, placed, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);
            var detail = AblePayCheckoutStart.StartFailureMessage(ex);
            return Result.Failure<CustomerCheckoutDto>(new Error(
                "payments.razorpay_create_failed",
                detail,
                ErrorCategory.Validation));
        }
    }

    /// <summary>
    /// Payment could not be started, so the draft orders are cancelled through the normal cancel
    /// command (cancel reason, notifications and discount handling stay in one place). Drafts
    /// never reserve stock, so there is no stock to give back.
    /// </summary>
    private async Task CancelFailedCheckoutDraftsAsync(
        Guid customerId,
        IReadOnlyCollection<CustomerOrderDto> placed,
        CancellationToken cancellationToken)
    {
        foreach (var orderDto in placed)
        {
            try
            {
                var result = await mediator.Send(
                    new CancelCustomerOrderCommand(
                        customerId,
                        orderDto.Id,
                        Expired: true,
                        NotifyCustomer: false,
                        SystemCancelReason: OrderCancelReasons.CheckoutFailed),
                    cancellationToken);
                if (!result.IsSuccess)
                    logger.LogWarning(
                        "Failed checkout draft {OrderId} was not cancelled: {Error}",
                        orderDto.Id,
                        result.Errors.FirstOrDefault()?.Description);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not cancel failed checkout draft {OrderId}.", orderDto.Id);
            }
        }
    }
}

public sealed record VerifyCustomerCheckoutCommand(
    Guid CustomerId,
    Guid CheckoutSessionId,
    string RazorpayOrderId,
    string RazorpayPaymentId,
    string RazorpaySignature) : ICommand<CustomerCheckoutDto>;

internal sealed class VerifyCustomerCheckoutCommandHandler(
    ICustomerRepository customers,
    IDiscountCodeRepository discountCodes,
    IRazorpayPaymentService razorpay,
    ISequentialDispatchService dispatch,
    IEmailService email,
    CustomerSmsNotifier customerSms,
    ILogger<VerifyCustomerCheckoutCommandHandler> logger) : ICommandHandler<VerifyCustomerCheckoutCommand, CustomerCheckoutDto>
{
    public async Task<Result<CustomerCheckoutDto>> Handle(VerifyCustomerCheckoutCommand request, CancellationToken cancellationToken)
    {
        if (!razorpay.VerifyPaymentSignature(request.RazorpayOrderId, request.RazorpayPaymentId, request.RazorpaySignature))
        {
            return Result.Failure<CustomerCheckoutDto>(new Error(
                "payments.invalid_signature",
                "Payment verification failed.",
                ErrorCategory.Validation));
        }

        var session = await customers.GetCheckoutSessionByIdAsync(request.CheckoutSessionId, cancellationToken);
        if (session is null || session.CustomerId != request.CustomerId)
            return Result.Failure<CustomerCheckoutDto>(new Error("payments.session_not_found", "Checkout session not found.", ErrorCategory.NotFound));

        if (!string.Equals(session.RazorpayOrderId, request.RazorpayOrderId, StringComparison.Ordinal))
            return Result.Failure<CustomerCheckoutDto>(new Error("payments.order_mismatch", "Payment does not match this checkout.", ErrorCategory.Validation));

        await CheckoutPaymentActivator.MarkPaidAndDispatchAsync(
            customers,
            discountCodes,
            dispatch,
            email,
            customerSms,
            logger,
            session,
            request.RazorpayPaymentId,
            cancellationToken);

        var orders = await LoadOrderDtos(customers, session.Id, cancellationToken);
        return Result.Success(new CustomerCheckoutDto(
            session.Id,
            razorpay.KeyId,
            session.RazorpayOrderId,
            session.Amount,
            session.Currency,
            session.PaymentLinkUrl,
            orders,
            []));
    }

    private static async Task<List<CustomerOrderDto>> LoadOrderDtos(
        ICustomerRepository customers,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var entities = await customers.GetOrdersByCheckoutSessionIdAsync(sessionId, cancellationToken);
        var result = new List<CustomerOrderDto>();
        foreach (var o in entities)
        {
            var row = await customers.GetCustomerOrderAsync(o.CustomerId, o.Id, cancellationToken);
            if (row is null) continue;
            result.Add(MapOrder(row));
        }

        return result;
    }

    internal static CustomerOrderDto MapOrder(CustomerRentalOrderWithListing row)
    {
        var o = row.Order;
        var listing = row.Listing;
        var vendorName = listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor";
        return new CustomerOrderDto(
            o.Id,
            o.OrderNumber,
            o.VendorProductListingId,
            listing?.ListingTitle ?? "Item",
            vendorName,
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
            DoctorId: o.DoctorReference?.DoctorId,
            RentalPricingPlanId: o.RentalPricingPlanId,
            RentalDurationLabel: o.RentalDurationLabel,
            RentalDurationDays: o.RentalDurationDays,
            RentalNormalPrice: o.RentalNormalPrice,
            RentalDiscountType: o.RentalDiscountType,
            RentalDiscountValue: o.RentalDiscountValue,
            RentalFinalPrice: o.RentalFinalPrice,
            IsExtended: o.IsExtended,
            DiscountCode: o.DiscountCode,
            DiscountAmount: o.DiscountAmount);
    }
}

public sealed record ProcessRazorpayWebhookCommand(string RawBody, string SignatureHeader) : ICommand<bool>;

internal sealed class ProcessRazorpayWebhookCommandHandler(
    ICustomerRepository customers,
    IDiscountCodeRepository discountCodes,
    ISequentialDispatchService dispatch,
    IRazorpayPaymentService razorpay,
    IOptions<RazorpayOptions> razorpayOptions,
    IMediator mediator,
    IEmailService email,
    CustomerSmsNotifier customerSms,
    ILogger<ProcessRazorpayWebhookCommandHandler> logger) : ICommandHandler<ProcessRazorpayWebhookCommand, bool>
{
    public async Task<Result<bool>> Handle(ProcessRazorpayWebhookCommand request, CancellationToken cancellationToken)
    {
        var webhookSecret = razorpayOptions.Value.WebhookSecret;
        if (!string.IsNullOrWhiteSpace(webhookSecret))
        {
            if (!razorpay.VerifyWebhookSignature(request.RawBody, request.SignatureHeader))
            {
                return Result.Failure<bool>(new Error(
                    "payments.invalid_webhook_signature",
                    "Invalid webhook signature.",
                    ErrorCategory.Validation));
            }
        }
        else
        {
            logger.LogWarning("Razorpay webhook accepted without signature verification (WebhookSecret not configured).");
        }

        using var doc = JsonDocument.Parse(request.RawBody);
        var root = doc.RootElement;
        var eventName = root.TryGetProperty("event", out var ev) ? ev.GetString() : null;
        if (string.IsNullOrWhiteSpace(eventName))
            return Result.Success(true);

        if (eventName is "payment.captured" or "order.paid")
        {
            var applied = await TryActivateFromPaymentEntity(root, cancellationToken);
            if (!applied)
            {
                return Result.Failure<bool>(new Error(
                    "payments.extension_apply_failed",
                    "Extension payment could not be applied.",
                    ErrorCategory.Validation));
            }
        }
        else if (eventName is "payment_link.paid")
            await TryActivateFromPaymentLink(root, cancellationToken);

        return Result.Success(true);
    }

    private async Task<bool> TryActivateFromPaymentEntity(JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("payload", out var payload))
            return true;

        string? orderId = null;
        string? paymentId = null;

        if (payload.TryGetProperty("payment", out var paymentWrap) &&
            paymentWrap.TryGetProperty("entity", out var payment))
        {
            paymentId = payment.TryGetProperty("id", out var pid) ? pid.GetString() : null;
            orderId = payment.TryGetProperty("order_id", out var oid) ? oid.GetString() : null;
        }

        if (string.IsNullOrWhiteSpace(orderId) &&
            payload.TryGetProperty("order", out var orderWrap) &&
            orderWrap.TryGetProperty("entity", out var orderEntity))
        {
            orderId = orderEntity.TryGetProperty("id", out var oid2) ? oid2.GetString() : null;
        }

        if (string.IsNullOrWhiteSpace(orderId))
            return true;

        var session = await customers.GetCheckoutSessionByRazorpayOrderIdAsync(orderId, cancellationToken);
        if (session is null)
            return true;

        if (string.Equals(session.Source, CheckoutSessionSources.RentalExtension, StringComparison.OrdinalIgnoreCase))
        {
            var applied = await ExtensionPaymentActivator.ApplyAsync(
                customers, mediator, email, logger, session, paymentId, cancellationToken);
            if (!applied.IsSuccess)
                logger.LogWarning("Rental extension payment {RazorpayOrderId} was captured but not applied: {Error}", orderId, applied.Errors.FirstOrDefault()?.Description);
            return applied.IsSuccess;
        }

        await CheckoutPaymentActivator.MarkPaidAndDispatchAsync(
            customers, discountCodes, dispatch, email, customerSms, logger, session, paymentId, cancellationToken);
        return true;
    }

    private async Task TryActivateFromPaymentLink(JsonElement root, CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("payload", out var payload) ||
            !payload.TryGetProperty("payment_link", out var linkWrap) ||
            !linkWrap.TryGetProperty("entity", out var link))
            return;

        var linkId = link.TryGetProperty("id", out var lid) ? lid.GetString() : null;
        if (string.IsNullOrWhiteSpace(linkId))
            return;

        string? paymentId = null;
        string? orderId = null;
        if (payload.TryGetProperty("payment", out var paymentWrap) &&
            paymentWrap.TryGetProperty("entity", out var payment))
        {
            paymentId = payment.TryGetProperty("id", out var pid) ? pid.GetString() : null;
            orderId = payment.TryGetProperty("order_id", out var oid) ? oid.GetString() : null;
        }

        var session = await customers.GetCheckoutSessionByPaymentLinkIdAsync(linkId, cancellationToken);
        if (session is null)
            return;

        if (!string.IsNullOrWhiteSpace(orderId) && string.IsNullOrWhiteSpace(session.RazorpayOrderId))
            session.RazorpayOrderId = orderId;

        await CheckoutPaymentActivator.MarkPaidAndDispatchAsync(
            customers, discountCodes, dispatch, email, customerSms, logger, session, paymentId, cancellationToken);
    }
}

internal static class CheckoutPaymentActivator
{
    public static async Task MarkPaidAndDispatchAsync(
        ICustomerRepository customers,
        IDiscountCodeRepository discountCodes,
        ISequentialDispatchService dispatch,
        IEmailService email,
        CustomerSmsNotifier customerSms,
        ILogger logger,
        CustomerCheckoutSession session,
        string? razorpayPaymentId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(session.Status, CheckoutSessionStatuses.Paid, StringComparison.OrdinalIgnoreCase))
        {
            await discountCodes.MarkPaidBySessionAsync(session.Id, cancellationToken);
            return;
        }

        session.Status = CheckoutSessionStatuses.Paid;
        session.PaidAt = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(razorpayPaymentId))
            session.RazorpayPaymentId = razorpayPaymentId;
        session.ModifiedOnUtc = DateTime.UtcNow;
        await customers.UpdateCheckoutSessionAsync(session, cancellationToken);
        await customers.SaveChangesAsync(cancellationToken);
        await discountCodes.MarkPaidBySessionAsync(session.Id, cancellationToken);

        await PaymentInvoiceMailer.SendOrderPaymentAsync(customers, email, logger, session, cancellationToken);

        var orders = await customers.GetOrdersByCheckoutSessionIdAsync(session.Id, cancellationToken);
        foreach (var order in orders)
        {
            // The draft was already cancelled or expired (stock released) before the money arrived.
            // Never lose that payment: open a refund review so BlinksMed returns it.
            if (string.Equals(order.Status, "cancelled", StringComparison.OrdinalIgnoreCase)
                || string.Equals(order.Status, "canceled", StringComparison.OrdinalIgnoreCase))
            {
                var refund = await OrderCancellationRefunds.TryOpenAsync(
                    customers,
                    order,
                    CancellationOutcomes.Cancelled,
                    CancellationActors.System,
                    null,
                    cancellationToken);
                if (refund.IsSuccess && refund.Value is not null)
                {
                    await customers.AddCustomerNotificationAsync(
                        new CustomerNotification
                        {
                            Id = Guid.NewGuid(),
                            CustomerId = order.CustomerId,
                            Title = $"Payment received for cancelled order {order.OrderNumber}",
                            Body = "Your payment arrived after this order was cancelled. BlinksMed will review it and refund you.",
                            NotificationType = CustomerNotificationTypes.OrderCancelled,
                            RelatedOrderId = order.Id,
                        },
                        cancellationToken);
                }

                await customers.SaveChangesAsync(cancellationToken);
                continue;
            }

            if (!string.Equals(order.Status, "awaiting_payment", StringComparison.OrdinalIgnoreCase))
                continue;

            var agg = await customers.GetListingForCustomerAsync(order.VendorProductListingId, cancellationToken);
            if (agg is null)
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
                continue;
            }

            var placementTitle = string.IsNullOrWhiteSpace(agg.ListingTitle) ? "item" : agg.ListingTitle;
            order.Status = "awaiting_vendor_acceptance";
            await customers.RemoveAwaitingPaymentNotificationsAsync(order.Id, cancellationToken);
            await customers.UpdateCustomerRentalOrderAsync(order, cancellationToken);
            await customers.SaveChangesAsync(cancellationToken);

            var started = await dispatch.StartWaveAsync(
                order,
                agg.ProductId,
                [],
                placementTitle,
                cancellationToken);
            await dispatch.PersistAsync(cancellationToken);

            if (started)
            {
                await customers.AddCustomerNotificationAsync(
                    new CustomerNotification
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = order.CustomerId,
                        Title = $"Order {order.OrderNumber} submitted",
                        Body = $"Your {order.OrderType} request for \"{placementTitle}\" is awaiting vendor acceptance.",
                        NotificationType = "order_pending",
                        RelatedOrderId = order.Id,
                    },
                    cancellationToken);
                await customerSms.TrySendAsync(
                    order.CustomerId,
                    SmsTemplates.CustomerOrderPending(order.OrderNumber),
                    CustomerSmsKind.OrderPlaced,
                    cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
            }
            else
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
                await customers.AddCustomerNotificationAsync(
                    new CustomerNotification
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = order.CustomerId,
                        Title = $"Order {order.OrderNumber} dispatch failed",
                        Body = "Payment received, but no eligible vendor is available right now. Support will follow up.",
                        NotificationType = "order_dispatch_failed",
                        RelatedOrderId = order.Id,
                    },
                    cancellationToken);
                await customers.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
