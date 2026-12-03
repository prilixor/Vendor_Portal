using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Payments;
using Prilixor.VendorPortal.Domain.Options;

namespace Prilixor.VendorPortal.Infrastructure.Services;

public sealed class AblePayPaymentService(
    IHttpClientFactory httpClientFactory,
    IOptions<AblePayOptions> options,
    ILogger<AblePayPaymentService> logger) : IAblePayPaymentService
{
    private readonly AblePayOptions _options = options.Value;

    public bool IsConfigured =>
        _options.Enabled
        && !string.IsNullOrWhiteSpace(_options.ApiBaseUrl)
        && !string.IsNullOrWhiteSpace(_options.ApiKey)
        && !string.IsNullOrWhiteSpace(_options.Salt);

    public bool CanVerifyCallbacks => !string.IsNullOrWhiteSpace(_options.Salt);

    public string Mode =>
        string.Equals(_options.Mode, "LIVE", StringComparison.OrdinalIgnoreCase) ? "LIVE" : "TEST";

    public async Task<AblePayPaymentUrl> CreatePaymentUrlAsync(
        AblePayCreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(request.OrderId) || request.OrderId.Trim().Length > AblePayOrderIds.MaxLength)
            throw new InvalidOperationException("AblePay order id must be 1 to 30 characters.");
        if (request.Amount < 1m)
            throw new InvalidOperationException("AblePay amount must be at least 1.00 INR.");
        if (string.IsNullOrWhiteSpace(request.ReturnUrl))
            throw new InvalidOperationException("AblePay return URL is required.");
        if (string.IsNullOrWhiteSpace(request.Customer.Name)
            || string.IsNullOrWhiteSpace(request.Customer.Email)
            || string.IsNullOrWhiteSpace(request.Customer.Phone)
            || string.IsNullOrWhiteSpace(request.Customer.City)
            || string.IsNullOrWhiteSpace(request.Customer.ZipCode))
            throw new InvalidOperationException("AblePay requires the customer name, email, phone, city, and pin code.");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["api_key"] = _options.ApiKey.Trim(),
            ["order_id"] = request.OrderId.Trim(),
            ["mode"] = Mode,
            ["amount"] = request.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = "INR",
            ["description"] = TrimTo(request.Description, 255),
            ["name"] = TrimTo(request.Customer.Name, 255),
            ["email"] = TrimTo(request.Customer.Email, 255),
            ["phone"] = TrimTo(request.Customer.Phone, 30),
            ["city"] = TrimTo(request.Customer.City, 255),
            ["country"] = string.IsNullOrWhiteSpace(request.Customer.Country) ? "IND" : TrimTo(request.Customer.Country, 100),
            ["zip_code"] = TrimTo(request.Customer.ZipCode, 20),
            ["return_url"] = request.ReturnUrl.Trim(),
            ["expiry_in_minutes"] = "30",
        };
        AddIfPresent(fields, "address_line_1", request.Customer.AddressLine1);
        AddIfPresent(fields, "state", request.Customer.State);
        AddIfPresent(fields, "return_url_failure", request.ReturnUrlFailure);
        AddIfPresent(fields, "return_url_cancel", request.ReturnUrlCancel);
        fields["hash"] = AblePayHash.Compute(_options.Salt.Trim(), fields);

        using var doc = await PostFormAsync("/v2/getpaymentrequesturl", fields, cancellationToken);
        var root = doc.RootElement;
        if (!root.TryGetProperty("data", out var data))
            throw new InvalidOperationException(ReadError(root) ?? "AblePay did not return a payment URL.");

        var url = data.TryGetProperty("url", out var urlEl) ? urlEl.GetString() : null;
        var uuid = data.TryGetProperty("uuid", out var uuidEl) ? uuidEl.GetString() : null;
        var orderId = data.TryGetProperty("order_id", out var orderEl) ? orderEl.GetString() : request.OrderId;
        var expiry = data.TryGetProperty("expiry_datetime", out var expiryEl) ? expiryEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(uuid))
            throw new InvalidOperationException("AblePay payment URL response was incomplete.");

        return new AblePayPaymentUrl(url, uuid, orderId ?? request.OrderId, expiry);
    }

    public async Task<AblePayPaymentStatus> GetPaymentStatusAsync(string orderId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(orderId))
            throw new InvalidOperationException("AblePay order id is required.");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["api_key"] = _options.ApiKey.Trim(),
            ["order_id"] = orderId.Trim(),
        };
        fields["hash"] = AblePayHash.Compute(_options.Salt.Trim(), fields);

        using var doc = await PostFormAsync("/v2/paymentstatus", fields, cancellationToken);
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out _))
            throw new InvalidOperationException(ReadError(root) ?? "AblePay payment status failed.");

        if (!root.TryGetProperty("data", out var data))
            return new AblePayPaymentStatus(orderId, null, null, null, false);

        var row = data.ValueKind == JsonValueKind.Array
            ? data.EnumerateArray().FirstOrDefault()
            : data;
        if (row.ValueKind != JsonValueKind.Object)
            return new AblePayPaymentStatus(orderId, null, null, null, false);

        var code = JsonText(row, "response_code");
        return new AblePayPaymentStatus(
            JsonText(row, "order_id") ?? orderId,
            JsonText(row, "transaction_id"),
            code,
            JsonText(row, "response_message"),
            code == "0");
    }

    public async Task<AblePayRefundResult> RefundAsync(AblePayRefundRequest request, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(request.TransactionId))
            throw new InvalidOperationException("AblePay transaction id is required for a refund.");
        if (request.Amount <= 0m)
            throw new InvalidOperationException("Refund amount must be greater than zero.");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["api_key"] = _options.ApiKey.Trim(),
            ["transaction_id"] = request.TransactionId.Trim(),
            ["merchant_refund_id"] = TrimTo(request.MerchantRefundId, 30),
            ["amount"] = request.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["description"] = TrimTo(request.Description, 500),
        };
        fields["hash"] = AblePayHash.Compute(_options.Salt.Trim(), fields);

        using var doc = await PostFormAsync("/v2/refundrequest", fields, cancellationToken);
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out _))
            return new AblePayRefundResult(false, null, ReadError(root) ?? "AblePay refund was rejected.");

        var data = root.TryGetProperty("data", out var dataEl) ? dataEl : root;
        if (data.ValueKind == JsonValueKind.Array)
            data = data.EnumerateArray().FirstOrDefault();
        var refundId = JsonText(data, "refund_id");
        var message = JsonText(data, "message");
        return new AblePayRefundResult(!string.IsNullOrWhiteSpace(refundId) || data.ValueKind == JsonValueKind.Object, refundId, message);
    }

    public bool VerifyCallback(IReadOnlyDictionary<string, string> fields)
    {
        if (!CanVerifyCallbacks)
            return false;
        return AblePayHash.Verify(_options.Salt.Trim(), fields);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("AblePay is not configured. Set AblePay:Enabled, ApiBaseUrl, ApiKey, and Salt.");
    }

    private async Task<JsonDocument> PostFormAsync(
        string path,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        var baseUrl = _options.ApiBaseUrl.Trim().TrimEnd('/');
        var client = httpClientFactory.CreateClient("AblePay");
        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + path)
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(body))
            throw new InvalidOperationException($"AblePay returned an empty response ({(int)response.StatusCode}).");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "AblePay response was not JSON for {Path}", path);
            throw new InvalidOperationException("AblePay returned a response that was not JSON.");
        }

        if (!response.IsSuccessStatusCode && doc.RootElement.TryGetProperty("error", out _))
        {
            var message = ReadError(doc.RootElement) ?? "AblePay request failed.";
            doc.Dispose();
            throw new InvalidOperationException(message);
        }

        return doc;
    }

    private static string? ReadError(JsonElement root)
    {
        if (!root.TryGetProperty("error", out var error))
            return null;
        var message = JsonText(error, "message");
        var code = JsonText(error, "code");
        if (!string.IsNullOrWhiteSpace(message) && !string.IsNullOrWhiteSpace(code))
            return $"{code}: {message}";
        return message ?? code;
    }

    private static string? JsonText(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => null,
            _ => value.GetRawText(),
        };
    }

    private static void AddIfPresent(IDictionary<string, string> fields, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            fields[name] = value.Trim();
    }

    private static string TrimTo(string? value, int max) 
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= max ? text : text[..max];
    }
}
