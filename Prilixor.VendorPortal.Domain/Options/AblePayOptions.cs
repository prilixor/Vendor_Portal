namespace Prilixor.VendorPortal.Domain.Options;

/// <summary>
/// Admin merchant account at AblePay. Customer payments are collected into this one account.
/// Secrets stay on the server. Checkout keeps using Razorpay until <see cref="Enabled"/> is turned on
/// and the TEST credentials have been stored.
/// </summary>
public sealed class AblePayOptions
{
    public const string SectionName = "AblePay";

    /// <summary>When false, BlinksMed does not send customers to AblePay.</summary>
    public bool Enabled { get; set; }

    /// <summary>Host only, for example https://pg.example.com. The guide calls this pg_api_url.</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Used for the SHA-512 request and response hash. Never send this to the browser or the mobile app.</summary>
    public string Salt { get; set; } = string.Empty;

    public string EncryptionKey { get; set; } = string.Empty;

    public string DecryptionKey { get; set; } = string.Empty;

    /// <summary>TEST or LIVE. Anything other than LIVE is sent as TEST.</summary>
    public string Mode { get; set; } = "TEST";

    /// <summary>
    /// This API's address, with no path. AblePay sends the browser to
    /// {CallbackBaseUrl}/api/payments/ablepay/return.
    /// </summary>
    public string CallbackBaseUrl { get; set; } = string.Empty;
}
