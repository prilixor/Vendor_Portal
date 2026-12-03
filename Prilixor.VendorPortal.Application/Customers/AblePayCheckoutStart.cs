using Microsoft.Extensions.Configuration;
using Prilixor.Shared.Models;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Payments;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.Application.Customers;

/// <summary>
/// Opens one AblePay payment for an existing checkout session. The customer pays the Admin account.
/// </summary>
internal static class AblePayCheckoutStart
{
    public static async Task<Result<AblePayPaymentUrl>> CreateAsync(
        IAblePayPaymentService ablePay,
        ICustomerRepository customers,
        IConfiguration configuration,
        CustomerCheckoutSession session,
        Guid? addressId,
        string description,
        CancellationToken cancellationToken)
    {
        var callbackBase = configuration["AblePay:CallbackBaseUrl"]?.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(callbackBase))
        {
            return Result.Failure<AblePayPaymentUrl>(new Error(
                "payments.ablepay_return_url",
                "AblePay return address is not configured.",
                ErrorCategory.Validation));
        }

        var customer = await customers.GetCustomerByIdAsync(session.CustomerId, cancellationToken);
        if (customer is null)
            return Result.Failure<AblePayPaymentUrl>(new Error("customers.not_found", "Customer not found.", ErrorCategory.NotFound));

        if (string.IsNullOrWhiteSpace(customer.FullName)
            || string.IsNullOrWhiteSpace(customer.Email)
            || string.IsNullOrWhiteSpace(customer.Phone))
        {
            return Result.Failure<AblePayPaymentUrl>(new Error(
                "payments.ablepay_customer",
                "Add your name, email, and phone before paying.",
                ErrorCategory.Validation));
        }

        var address = await ResolveAddressAsync(customers, session.CustomerId, addressId, cancellationToken);
        if (address is null
            || string.IsNullOrWhiteSpace(address.City)
            || string.IsNullOrWhiteSpace(address.Postal))
        {
            return Result.Failure<AblePayPaymentUrl>(new Error(
                "payments.ablepay_address",
                "Add a delivery address with city and pin code before paying.",
                ErrorCategory.Validation));
        }

        var returnUrl = $"{callbackBase}/api/payments/ablepay/return";
        var orderId = AblePayOrderIds.Create();
        var payment = await ablePay.CreatePaymentUrlAsync(
            new AblePayCreatePaymentRequest(
                orderId,
                session.Amount,
                description,
                new AblePayCustomer(
                    customer.FullName.Trim(),
                    customer.Email.Trim(),
                    customer.Phone.Trim(),
                    address.City.Trim(),
                    address.Postal.Trim(),
                    string.IsNullOrWhiteSpace(address.Line1) ? null : address.Line1.Trim(),
                    string.IsNullOrWhiteSpace(address.State) ? null : address.State.Trim()),
                returnUrl,
                returnUrl,
                returnUrl),
            cancellationToken);

        session.PaymentProvider = PaymentProviders.AblePay;
        session.AblePayOrderId = string.IsNullOrWhiteSpace(payment.OrderId) ? orderId : payment.OrderId;
        session.PaymentLinkUrl = payment.Url;
        session.RazorpayOrderId = null;
        session.RazorpayPaymentLinkId = null;
        return Result.Success(payment);
    }

    public static string StartFailureMessage(Exception ex)
    {
        if (ex is InvalidOperationException testMode
            && testMode.Message.Contains("1090", StringComparison.Ordinal))
        {
            return "AblePay test mode is turned off for this merchant. Ask AblePay to enable TEST before trying again.";
        }

        if (ex is InvalidOperationException ablePayError
            && ablePayError.Message.Length is > 0 and <= 240
            && ablePayError.Message.Contains("api_key", StringComparison.OrdinalIgnoreCase) == false
            && ablePayError.Message.Contains("salt", StringComparison.OrdinalIgnoreCase) == false)
        {
            return ablePayError.Message;
        }

        return "Unable to start payment. Please try again.";
    }

    private static async Task<CustomerAddress?> ResolveAddressAsync(
        ICustomerRepository customers,
        Guid customerId,
        Guid? addressId,
        CancellationToken cancellationToken)
    {
        if (addressId is Guid selectedId)
        {
            var selected = await customers.GetCustomerAddressByIdAsync(customerId, selectedId, cancellationToken);
            if (selected is not null)
                return selected;
        }

        var addresses = await customers.GetCustomerAddressesAsync(customerId, cancellationToken);
        return addresses.FirstOrDefault(address => address.IsDefault && !address.IsDeleted)
            ?? addresses.FirstOrDefault(address => !address.IsDeleted);
    }
}
