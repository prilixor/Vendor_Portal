using Prilixor.Shared.Abstractions.DB;

namespace Prilixor.VendorPortal.Domain.Customers;

public class CustomerRentalOrder : AuditableEntity<Guid>, ISoftDelete
{
    public string OrderNumber { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public Guid VendorProductListingId { get; set; }
    public Guid? CustomerAddressId { get; set; }
    public int Quantity { get; set; }
    /// <summary>Number of periods for <see cref="RentalPeriodUnit"/> (days, weeks, or months).</summary>
    public int RentalDays { get; set; }
    /// <summary>Billing unit: day | week | month. Daily remains supported for future UI enablement.</summary>
    public string RentalPeriodUnit { get; set; } = "day";
    public string OrderType { get; set; } = "rent";
    public string DeliveryOption { get; set; } = "standard";
    public string Status { get; set; } = "pending";
    public decimal SubtotalAmount { get; set; }
    public decimal VendorSubtotalAmount { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal ServiceFeeAmount { get; set; }
    public decimal DistanceFeeAmount { get; set; }
    public decimal ExpressFeeAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsExtended { get; set; }
    public Guid? ProductVariantId { get; set; }
    /// <summary>Selected Admin rental duration plan (null for legacy week/month orders).</summary>
    public Guid? RentalPricingPlanId { get; set; }
    public string? RentalDurationLabel { get; set; }
    public int? RentalDurationDays { get; set; }
    public decimal? RentalNormalPrice { get; set; }
    /// <summary>none | fixed | percentage</summary>
    public string? RentalDiscountType { get; set; }
    public decimal? RentalDiscountValue { get; set; }
    public decimal? RentalFinalPrice { get; set; }
    /// <summary>Set when an admin staff member placed the order on behalf of the customer.</summary>
    public Guid? PlacedByAdminId { get; set; }
    /// <summary>When set, dispatch offers this vendor first. Null keeps nearest-vendor dispatch.</summary>
    public Guid? PreferredVendorId { get; set; }
    /// <summary>Checkout session that must be paid before dispatch starts.</summary>
    public Guid? CheckoutSessionId { get; set; }
    /// <summary>Checkout discount code applied to the item price. Vendor payout is unchanged.</summary>
    public Guid? DiscountCodeId { get; set; }
    public string? DiscountCode { get; set; }
    public decimal DiscountAmount { get; set; }

    /// <summary>Who ended the order: customer | admin | system. Set when the status becomes cancelled.</summary>
    public string? CancelledBy { get; set; }
    /// <summary>Why it was cancelled, see <see cref="OrderCancelReasons"/>.</summary>
    public string? CancelReason { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    /// <summary>Records who cancelled the order and why. The caller still sets <see cref="Status"/>.</summary>
    public void RecordCancellation(string cancelledBy, string reason)
    {
        CancelledBy = cancelledBy;
        CancelReason = reason;
        CancelledAt = DateTimeOffset.UtcNow;
    }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }

    public Customer Customer { get; set; } = null!;
    /// <summary>Listing rows live in the vendor database; use <see cref="VendorProductListingId"/> when querying the vendor DbContext.</summary>
    public CustomerAddress? CustomerAddress { get; set; }
    public CustomerOrderDoctorReference? DoctorReference { get; set; }
    public ICollection<CustomerOrderImage> Images { get; set; } = [];
    public ICollection<CustomerOrderPrescriptionFile> PrescriptionFiles { get; set; } = [];
}
