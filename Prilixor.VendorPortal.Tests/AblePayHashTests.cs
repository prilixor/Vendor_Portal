using Prilixor.VendorPortal.Application.Payments;

namespace Prilixor.VendorPortal.Tests;

public class AblePayHashTests
{
    private const string Salt = "test-salt";

    private static readonly Dictionary<string, string> Fields = new(StringComparer.Ordinal)
    {
        ["order_id"] = "BMORDER1",
        ["amount"] = "10.50",
        ["currency"] = "INR",
        ["api_key"] = "key-1",
        ["email"] = "",
    };

    [Fact]
    public void Hash_sorts_values_and_skips_empty_fields()
    {
        var hash = AblePayHash.Compute(Salt, Fields);

        Assert.Equal(
            "F9E4776B159279038F854A8BC2E3B92429357C4A4E712A59B023A9C22AAC1FA448C51255E307176C2E1D84FB7B014281EE64821AA5623F9C826B4940607A0C5E",
            hash);
    }

    [Fact]
    public void Verify_accepts_the_matching_hash_and_rejects_a_changed_amount()
    {
        var posted = new Dictionary<string, string>(Fields, StringComparer.Ordinal)
        {
            ["hash"] = AblePayHash.Compute(Salt, Fields),
        };

        Assert.True(AblePayHash.Verify(Salt, posted));

        posted["amount"] = "10.51";
        Assert.False(AblePayHash.Verify(Salt, posted));
    }

    [Fact]
    public void Verify_rejects_a_callback_with_no_hash()
    {
        Assert.False(AblePayHash.Verify(Salt, Fields));
    }

    [Fact]
    public void Order_id_fits_the_ablepay_limit()
    {
        var orderId = AblePayOrderIds.Create();

        Assert.Equal(AblePayOrderIds.MaxLength, orderId.Length);
        Assert.StartsWith("BM", orderId);
    }
}
