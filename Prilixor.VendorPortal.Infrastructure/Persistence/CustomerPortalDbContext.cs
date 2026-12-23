using Microsoft.EntityFrameworkCore;
using Prilixor.Shared.Abstractions.DB;
using Prilixor.VendorPortal.Domain.Customers;

namespace Prilixor.VendorPortal.Infrastructure.Persistence;

/// <summary>
/// Customer portal bounded context. Uses configuration key <c>CustomerPortalConnection</c> or falls back to <c>DefaultConnection</c> when unset.
/// </summary>
public sealed class CustomerPortalDbContext(DbContextOptions<CustomerPortalDbContext> options)
    : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<CustomerRentalOrder> CustomerRentalOrders => Set<CustomerRentalOrder>();
    public DbSet<CustomerRentalOrderExtension> CustomerRentalOrderExtensions => Set<CustomerRentalOrderExtension>();
    public DbSet<CustomerOrderReturn> CustomerOrderReturns => Set<CustomerOrderReturn>();
    public DbSet<CustomerOrderCancellationRefund> CustomerOrderCancellationRefunds => Set<CustomerOrderCancellationRefund>();
    public DbSet<CustomerRentalOrderBuyout> CustomerRentalOrderBuyouts => Set<CustomerRentalOrderBuyout>();
    public DbSet<CustomerRentalOrderAsset> CustomerRentalOrderAssets => Set<CustomerRentalOrderAsset>();
    public DbSet<CustomerOrderVendorOffer> CustomerOrderVendorOffers => Set<CustomerOrderVendorOffer>();
    public DbSet<CustomerNotification> CustomerNotifications => Set<CustomerNotification>();
    public DbSet<CustomerOrderEmergency> CustomerOrderEmergencies => Set<CustomerOrderEmergency>();
    public DbSet<CustomerNotificationPreference> CustomerNotificationPreferences => Set<CustomerNotificationPreference>();
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<CustomerFavorite> CustomerFavorites => Set<CustomerFavorite>();
    public DbSet<CustomerOrderDoctorReference> CustomerOrderDoctorReferences => Set<CustomerOrderDoctorReference>();
    public DbSet<CustomerOrderImage> CustomerOrderImages => Set<CustomerOrderImage>();
    public DbSet<CustomerOrderImageRequest> CustomerOrderImageRequests => Set<CustomerOrderImageRequest>();
    public DbSet<CustomerCheckoutSession> CustomerCheckoutSessions => Set<CustomerCheckoutSession>();
    public DbSet<CustomerCheckoutSessionOrder> CustomerCheckoutSessionOrders => Set<CustomerCheckoutSessionOrder>();
    public DbSet<CustomerOrderImageRequestOption> CustomerOrderImageRequestOptions => Set<CustomerOrderImageRequestOption>();
    public DbSet<CustomerOrderPrescriptionFile> CustomerOrderPrescriptionFiles => Set<CustomerOrderPrescriptionFile>();
    public DbSet<DiscountCode> DiscountCodes => Set<DiscountCode>();
    public DbSet<DiscountCodeProduct> DiscountCodeProducts => Set<DiscountCodeProduct>();
    public DbSet<DiscountCodeCategory> DiscountCodeCategories => Set<DiscountCodeCategory>();
    public DbSet<DiscountCodeRedemption> DiscountCodeRedemptions => Set<DiscountCodeRedemption>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<List<IDomainEvent>>();

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("customers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Email).HasColumnName("email").IsRequired(false);
            entity.Property(x => x.PasswordHash).HasColumnName("password_hash");
            entity.Property(x => x.FullName).HasColumnName("full_name");
            entity.Property(x => x.Phone).HasColumnName("phone").IsRequired(false);
            entity.Property(x => x.ProfilePhotoUrl).HasColumnName("profile_photo_url").IsRequired(false);
            entity.Property(x => x.PhoneVerifiedAt).HasColumnName("phone_verified_at").IsRequired(false);
            entity.Property(x => x.IsEmailVerified).HasColumnName("email_verified");
            entity.Property(x => x.EmailVerificationToken).HasColumnName("email_verification_token").IsRequired(false);
            entity.Property(x => x.EmailVerificationTokenExpiresAt).HasColumnName("email_verification_token_expires_at").IsRequired(false);
            entity.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasMany(x => x.Addresses).WithOne(x => x.Customer).HasForeignKey(x => x.CustomerId);
        });

        modelBuilder.Entity<CustomerFavorite>(entity =>
        {
            entity.ToTable("customer_favorites");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorProductListingId).HasColumnName("vendor_product_listing_id");
            entity.Property(x => x.AddedAtUtc).HasColumnName("added_at_utc");
            entity.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId);
            // VendorProductListing is in another DbContext/database technically, so we ignore the navigation or map it loosely.
            entity.Ignore(x => x.VendorProductListing);
        });

        modelBuilder.Entity<CustomerAddress>(entity =>
        {
            entity.ToTable("customer_addresses");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.Label).HasColumnName("label");
            entity.Property(x => x.Line1).HasColumnName("line_1");
            entity.Property(x => x.City).HasColumnName("city");
            entity.Property(x => x.State).HasColumnName("state");
            entity.Property(x => x.Postal).HasColumnName("postal");
            entity.Property(x => x.Latitude).HasColumnName("latitude");
            entity.Property(x => x.Longitude).HasColumnName("longitude");
            entity.Property(x => x.IsDefault).HasColumnName("is_default");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
        });

        // Listing id references vendor DB — no cross-database FK.
        modelBuilder.Entity<CustomerRentalOrder>(entity =>
        {
            entity.ToTable("customer_rental_orders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.OrderNumber).HasColumnName("order_number");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorProductListingId).HasColumnName("vendor_product_listing_id");
            entity.Property(x => x.CustomerAddressId).HasColumnName("customer_address_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity");
            entity.Property(x => x.RentalDays).HasColumnName("rental_days");
            entity.Property(x => x.RentalPeriodUnit).HasColumnName("rental_period_unit");
            entity.Property(x => x.OrderType).HasColumnName("order_type");
            entity.Property(x => x.DeliveryOption).HasColumnName("delivery_option");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.SubtotalAmount).HasColumnName("subtotal_amount");
            entity.Property(x => x.VendorSubtotalAmount).HasColumnName("vendor_subtotal_amount");
            entity.Property(x => x.DepositAmount).HasColumnName("deposit_amount");
            entity.Property(x => x.ServiceFeeAmount).HasColumnName("service_fee_amount");
            entity.Property(x => x.DistanceFeeAmount).HasColumnName("distance_fee_amount");
            entity.Property(x => x.ExpressFeeAmount).HasColumnName("express_fee_amount");
            entity.Property(x => x.GstAmount).HasColumnName("gst_amount");
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount");
            entity.Property(x => x.StartDate).HasColumnName("start_date");
            entity.Property(x => x.EndDate).HasColumnName("end_date");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.Property(x => x.IsExtended).HasColumnName("is_extended");
            entity.Property(x => x.ProductVariantId).HasColumnName("product_variant_id");
            entity.Property(x => x.RentalPricingPlanId).HasColumnName("rental_pricing_plan_id");
            entity.Property(x => x.RentalDurationLabel).HasColumnName("rental_duration_label");
            entity.Property(x => x.RentalDurationDays).HasColumnName("rental_duration_days");
            entity.Property(x => x.RentalNormalPrice).HasColumnName("rental_normal_price");
            entity.Property(x => x.RentalDiscountType).HasColumnName("rental_discount_type");
            entity.Property(x => x.RentalDiscountValue).HasColumnName("rental_discount_value");
            entity.Property(x => x.RentalFinalPrice).HasColumnName("rental_final_price");
            entity.Property(x => x.PlacedByAdminId).HasColumnName("placed_by_admin_id");
            entity.Property(x => x.PreferredVendorId).HasColumnName("preferred_vendor_id");
            entity.Property(x => x.CheckoutSessionId).HasColumnName("checkout_session_id");
            entity.Property(x => x.DiscountCodeId).HasColumnName("discount_code_id");
            entity.Property(x => x.DiscountCode).HasColumnName("discount_code").HasMaxLength(20);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount");
            entity.Property(x => x.CancelledBy).HasColumnName("cancelled_by").HasMaxLength(20);
            entity.Property(x => x.CancelReason).HasColumnName("cancel_reason").HasMaxLength(40);
            entity.Property(x => x.CancelledAt).HasColumnName("cancelled_at");
            entity.HasOne(x => x.CustomerAddress)
                .WithMany()
                .HasForeignKey(x => x.CustomerAddressId)
                .IsRequired(false);
            entity.HasOne(x => x.Customer)
                .WithMany(x => x.Orders)
                .HasForeignKey(x => x.CustomerId);
        });

        modelBuilder.Entity<CustomerCheckoutSession>(entity =>
        {
            entity.ToTable("customer_checkout_sessions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.Source).HasColumnName("source");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.Amount).HasColumnName("amount");
            entity.Property(x => x.Currency).HasColumnName("currency");
            entity.Property(x => x.RazorpayOrderId).HasColumnName("razorpay_order_id");
            entity.Property(x => x.RazorpayPaymentId).HasColumnName("razorpay_payment_id");
            entity.Property(x => x.RazorpayPaymentLinkId).HasColumnName("razorpay_payment_link_id");
            entity.Property(x => x.PaymentProvider).HasColumnName("payment_provider").HasMaxLength(20);
            entity.Property(x => x.AblePayOrderId).HasColumnName("ablepay_order_id").HasMaxLength(30);
            entity.Property(x => x.AblePayTransactionId).HasColumnName("ablepay_transaction_id").HasMaxLength(40);
            entity.Property(x => x.AblePayPaymentMode).HasColumnName("ablepay_payment_mode").HasMaxLength(40);
            entity.Property(x => x.AblePayPaymentChannel).HasColumnName("ablepay_payment_channel").HasMaxLength(40);
            entity.Property(x => x.AblePayResponseCode).HasColumnName("ablepay_response_code").HasMaxLength(10);
            entity.Property(x => x.AblePayResponseMessage).HasColumnName("ablepay_response_message").HasMaxLength(255);
            entity.Property(x => x.PaymentLinkUrl).HasColumnName("payment_link_url");
            entity.Property(x => x.Receipt).HasColumnName("receipt");
            entity.Property(x => x.PaidAt).HasColumnName("paid_at");
            entity.Property(x => x.PlacedByAdminId).HasColumnName("placed_by_admin_id");
            entity.Property(x => x.DiscountCodeId).HasColumnName("discount_code_id");
            entity.Property(x => x.DiscountCode).HasColumnName("discount_code").HasMaxLength(20);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId);
            entity.HasMany(x => x.SessionOrders)
                .WithOne(x => x.CheckoutSession)
                .HasForeignKey(x => x.CheckoutSessionId);
        });

        modelBuilder.Entity<CustomerCheckoutSessionOrder>(entity =>
        {
            entity.ToTable("customer_checkout_session_orders");
            entity.HasKey(x => new { x.CheckoutSessionId, x.CustomerRentalOrderId });
            entity.Property(x => x.CheckoutSessionId).HasColumnName("checkout_session_id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerOrderDoctorReference>(entity =>
        {
            entity.ToTable("customer_order_doctor_references");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.DoctorId).HasColumnName("doctor_id");

            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            
            entity.HasOne(x => x.Order)
                .WithOne(x => x.DoctorReference)
                .HasForeignKey<CustomerOrderDoctorReference>(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerOrderImageRequest>(entity =>
        {
            entity.ToTable("customer_order_image_requests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.Message).HasColumnName("message");
            entity.Property(x => x.RequestedAt).HasColumnName("requested_at");
            entity.Property(x => x.ClosedAt).HasColumnName("closed_at");
            entity.Property(x => x.ClosedReason).HasColumnName("closed_reason");
            entity.Property(x => x.SelectedOptionId).HasColumnName("selected_option_id");

            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");

            entity.HasOne(x => x.Order)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);

            entity.HasOne<CustomerOrderImageRequestOption>()
                .WithMany()
                .HasForeignKey(x => x.SelectedOptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CustomerOrderImageRequestOption>(entity =>
        {
            entity.ToTable("customer_order_image_request_options");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.RequestId).HasColumnName("request_id");
            entity.Property(x => x.OptionNumber).HasColumnName("option_number");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(2000);

            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");

            entity.HasOne(x => x.Request)
                .WithMany(x => x.Options)
                .HasForeignKey(x => x.RequestId);
        });

        modelBuilder.Entity<CustomerOrderImage>(entity =>
        {
            entity.ToTable("customer_order_images");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.RequestId).HasColumnName("request_id");
            entity.Property(x => x.OptionId).HasColumnName("option_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id");
            entity.Property(x => x.StoredReference).HasColumnName("stored_reference");
            entity.Property(x => x.ThumbnailStoredReference).HasColumnName("thumbnail_stored_reference");
            entity.Property(x => x.OriginalFileName).HasColumnName("original_file_name");
            entity.Property(x => x.ContentType).HasColumnName("content_type");
            entity.Property(x => x.SortOrder).HasColumnName("sort_order");

            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");

            entity.HasOne(x => x.Order)
                .WithMany(x => x.Images)
                .HasForeignKey(x => x.CustomerRentalOrderId);

            entity.HasOne(x => x.Request)
                .WithMany(x => x.Images)
                .HasForeignKey(x => x.RequestId);

            entity.HasOne(x => x.Option)
                .WithMany(x => x.Images)
                .HasForeignKey(x => x.OptionId);
        });

        modelBuilder.Entity<CustomerOrderPrescriptionFile>(entity =>
        {
            entity.ToTable("customer_order_prescription_files");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id");
            entity.Property(x => x.StoredReference).HasColumnName("stored_reference");
            entity.Property(x => x.OriginalFileName).HasColumnName("original_file_name");
            entity.Property(x => x.ContentType).HasColumnName("content_type");
            entity.Property(x => x.SortOrder).HasColumnName("sort_order");
            entity.Property(x => x.UploadSource).HasColumnName("upload_source");

            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");

            entity.HasOne(x => x.Order)
                .WithMany(x => x.PrescriptionFiles)
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerRentalOrderExtension>(entity =>
        {
            entity.ToTable("customer_rental_order_extensions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.OriginalEndDate).HasColumnName("original_end_date");
            entity.Property(x => x.NewEndDate).HasColumnName("new_end_date");
            entity.Property(x => x.AdditionalDays).HasColumnName("additional_days");
            entity.Property(x => x.ExtensionAmount).HasColumnName("extension_amount");
            entity.Property(x => x.ServiceFeeAmount).HasColumnName("service_fee_amount");
            entity.Property(x => x.GstAmount).HasColumnName("gst_amount");
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerOrderReturn>(entity =>
        {
            entity.ToTable("customer_order_returns");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.DepositAmount).HasColumnName("deposit_amount").HasPrecision(12, 2);
            entity.Property(x => x.DamageAmount).HasColumnName("damage_amount").HasPrecision(12, 2);
            entity.Property(x => x.DamageReason).HasColumnName("damage_reason").HasMaxLength(500);
            entity.Property(x => x.DamageImagePaths).HasColumnName("damage_image_paths").HasColumnType("text");
            entity.Property(x => x.RefundAmount).HasColumnName("refund_amount").HasPrecision(12, 2);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(32);
            entity.Property(x => x.RefundMethod).HasColumnName("refund_method").HasMaxLength(20);
            entity.Property(x => x.RazorpayPaymentId).HasColumnName("razorpay_payment_id").HasMaxLength(64);
            entity.Property(x => x.RazorpayRefundId).HasColumnName("razorpay_refund_id").HasMaxLength(64);
            entity.Property(x => x.RefundReference).HasColumnName("refund_reference").HasMaxLength(120);
            entity.Property(x => x.RefundedAt).HasColumnName("refunded_at");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasIndex(x => x.CustomerRentalOrderId)
                .IsUnique()
                .HasFilter("is_deleted = false");
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerOrderCancellationRefund>(entity =>
        {
            entity.ToTable("customer_order_cancellation_refunds");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.Outcome).HasColumnName("outcome").HasMaxLength(32);
            entity.Property(x => x.ActorRole).HasColumnName("actor_role").HasMaxLength(20);
            entity.Property(x => x.ActorLabel).HasColumnName("actor_label").HasMaxLength(240);
            entity.Property(x => x.PaidAmount).HasColumnName("paid_amount").HasPrecision(12, 2);
            entity.Property(x => x.OriginalPaidAmount).HasColumnName("original_paid_amount").HasPrecision(12, 2);
            entity.Property(x => x.ExtensionPaidAmount).HasColumnName("extension_paid_amount").HasPrecision(12, 2);
            entity.Property(x => x.ChargeAmount).HasColumnName("charge_amount").HasPrecision(12, 2);
            entity.Property(x => x.ChargeReason).HasColumnName("charge_reason").HasMaxLength(500);
            entity.Property(x => x.RefundAmount).HasColumnName("refund_amount").HasPrecision(12, 2);
            entity.Property(x => x.RefundedOnlineAmount).HasColumnName("refunded_online_amount").HasPrecision(12, 2);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(32);
            entity.Property(x => x.HasOnlinePayment).HasColumnName("has_online_payment");
            entity.Property(x => x.RefundMethod).HasColumnName("refund_method").HasMaxLength(20);
            entity.Property(x => x.RazorpayPaymentId).HasColumnName("razorpay_payment_id").HasMaxLength(64);
            entity.Property(x => x.RazorpayRefundId).HasColumnName("razorpay_refund_id").HasMaxLength(240);
            entity.Property(x => x.RefundReference).HasColumnName("refund_reference").HasMaxLength(240);
            entity.Property(x => x.RefundedAt).HasColumnName("refunded_at");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasIndex(x => x.CustomerRentalOrderId)
                .IsUnique()
                .HasFilter("is_deleted = false");
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerRentalOrderBuyout>(entity =>
        {
            entity.ToTable("customer_rental_order_buyouts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.BaseBuyoutAmount).HasColumnName("base_buyout_amount");
            entity.Property(x => x.RentDeductionAmount).HasColumnName("rent_deduction_amount");
            entity.Property(x => x.ServiceFeeAmount).HasColumnName("service_fee_amount");
            entity.Property(x => x.GstAmount).HasColumnName("gst_amount");
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerOrderVendorOffer>(entity =>
        {
            entity.ToTable("customer_order_vendor_offers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id");
            entity.Property(x => x.VendorProductListingId).HasColumnName("vendor_product_listing_id");
            entity.Property(x => x.OfferRank).HasColumnName("offer_rank");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.RespondedAt).HasColumnName("responded_at");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);
        });

        modelBuilder.Entity<CustomerRentalOrderAsset>(entity =>
        {
            entity.ToTable("customer_rental_order_assets");
            entity.HasKey(x => new { x.CustomerRentalOrderId, x.VendorProductAssetId });
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.VendorProductAssetId).HasColumnName("vendor_product_asset_id");
            
            entity.HasOne(x => x.CustomerRentalOrder)
                .WithMany()
                .HasForeignKey(x => x.CustomerRentalOrderId);

            // VendorProductAsset is in ApplicationDbContext, ignore cross-context navigation.
            entity.Ignore(x => x.VendorProductAsset);
        });

        modelBuilder.Entity<CustomerNotification>(entity =>
        {
            entity.ToTable("customer_notifications");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.Title).HasColumnName("title");
            entity.Property(x => x.Body).HasColumnName("body");
            entity.Property(x => x.NotificationType).HasColumnName("notification_type");
            entity.Property(x => x.RelatedOrderId).HasColumnName("related_order_id");
            entity.Property(x => x.ReadAt).HasColumnName("read_at");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
            entity.HasOne(x => x.Customer)
                .WithMany(x => x.Notifications)
                .HasForeignKey(x => x.CustomerId);
        });

        modelBuilder.Entity<CustomerNotificationPreference>(entity =>
        {
            entity.ToTable("customer_notification_preferences");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.OrderStatusUpdatesEnabled).HasColumnName("order_status_updates_enabled");
            entity.Property(x => x.ExpirationRemindersEnabled).HasColumnName("expiration_reminders_enabled");
            entity.Property(x => x.DepositRefundsEnabled).HasColumnName("deposit_refunds_enabled");
            entity.Property(x => x.DirectMessagesEnabled).HasColumnName("direct_messages_enabled");
            entity.Property(x => x.MarketingEmailsEnabled).HasColumnName("marketing_emails_enabled");
            entity.Property(x => x.SmsNotificationsEnabled).HasColumnName("sms_notifications_enabled");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(x => x.Customer)
                .WithOne()
                .HasForeignKey<CustomerNotificationPreference>(x => x.CustomerId);
        });

        modelBuilder.Entity<ChatSession>(entity =>
        {
            entity.ToTable("chat_sessions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id").IsRequired(false);
            entity.Property(x => x.OrderId).HasColumnName("order_id").IsRequired(false);
            entity.Property(x => x.CounterpartyType).HasColumnName("counterparty_type").HasMaxLength(30);
            entity.Property(x => x.Subject).HasColumnName("subject");
            entity.Property(x => x.LastMessageAt).HasColumnName("last_message_at");
            entity.Property(x => x.IsClosed).HasColumnName("is_closed");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.Ignore(x => x.Vendor);
            entity.HasOne(x => x.Customer)
                .WithMany()
                .HasForeignKey(x => x.CustomerId);
            entity.HasOne(x => x.Order)
                .WithMany()
                .HasForeignKey(x => x.OrderId)
                .IsRequired(false);
        });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.ToTable("chat_messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ChatSessionId).HasColumnName("chat_session_id");
            entity.Property(x => x.SenderType).HasColumnName("sender_type");
            entity.Property(x => x.MessageText).HasColumnName("message_text");
            entity.Property(x => x.SentAt).HasColumnName("sent_at");
            entity.Property(x => x.IsRead).HasColumnName("is_read");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(x => x.ChatSession)
                .WithMany(x => x.Messages)
                .HasForeignKey(x => x.ChatSessionId);
        });

        modelBuilder.Entity<DiscountCode>(entity =>
        {
            entity.ToTable("discount_codes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(20);
            entity.Property(x => x.DiscountType).HasColumnName("discount_type").HasMaxLength(20);
            entity.Property(x => x.DiscountValue).HasColumnName("discount_value");
            entity.Property(x => x.MaxDiscountAmount).HasColumnName("max_discount_amount");
            entity.Property(x => x.MinimumItemTotal).HasColumnName("minimum_item_total");
            entity.Property(x => x.StartsAt).HasColumnName("starts_at");
            entity.Property(x => x.EndsAt).HasColumnName("ends_at");
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.MaxTotalUses).HasColumnName("max_total_uses");
            entity.Property(x => x.MaxUsesPerCustomer).HasColumnName("max_uses_per_customer");
            entity.Property(x => x.AppliesTo).HasColumnName("applies_to").HasMaxLength(10);
            entity.Property(x => x.ShowToCustomers).HasColumnName("show_to_customers");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasMany(x => x.Products).WithOne(x => x.DiscountCode).HasForeignKey(x => x.DiscountCodeId);
            entity.HasMany(x => x.Categories).WithOne(x => x.DiscountCode).HasForeignKey(x => x.DiscountCodeId);
            entity.HasMany(x => x.Redemptions).WithOne(x => x.DiscountCode).HasForeignKey(x => x.DiscountCodeId);
        });

        modelBuilder.Entity<DiscountCodeProduct>(entity =>
        {
            entity.ToTable("discount_code_products");
            entity.HasKey(x => new { x.DiscountCodeId, x.ProductId });
            entity.Property(x => x.DiscountCodeId).HasColumnName("discount_code_id");
            entity.Property(x => x.ProductId).HasColumnName("product_id");
        });

        modelBuilder.Entity<DiscountCodeCategory>(entity =>
        {
            entity.ToTable("discount_code_categories");
            entity.HasKey(x => new { x.DiscountCodeId, x.CategoryId });
            entity.Property(x => x.DiscountCodeId).HasColumnName("discount_code_id");
            entity.Property(x => x.CategoryId).HasColumnName("category_id");
        });

        modelBuilder.Entity<DiscountCodeRedemption>(entity =>
        {
            entity.ToTable("discount_code_redemptions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.DiscountCodeId).HasColumnName("discount_code_id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.CheckoutSessionId).HasColumnName("checkout_session_id");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(20);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.ModifiedBy).HasColumnName("updated_by");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(x => x.CheckoutSession)
                .WithMany()
                .HasForeignKey(x => x.CheckoutSessionId);
        });

        modelBuilder.Entity<CustomerOrderEmergency>(entity =>
        {
            entity.ToTable("customer_order_emergencies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CustomerRentalOrderId).HasColumnName("customer_rental_order_id");
            entity.Property(x => x.CustomerId).HasColumnName("customer_id");
            entity.Property(x => x.VendorId).HasColumnName("vendor_id");
            entity.Property(x => x.OrderNumber).HasColumnName("order_number").HasMaxLength(120);
            entity.Property(x => x.CustomerName).HasColumnName("customer_name").HasMaxLength(200);
            entity.Property(x => x.CustomerPhone).HasColumnName("customer_phone").HasMaxLength(40);
            entity.Property(x => x.VendorName).HasColumnName("vendor_name").HasMaxLength(200);
            entity.Property(x => x.ProductName).HasColumnName("product_name").HasMaxLength(300);
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(40);
            entity.Property(x => x.Note).HasColumnName("note");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(20);
            entity.Property(x => x.VendorNotified).HasColumnName("vendor_notified");
            entity.Property(x => x.AcknowledgedAt).HasColumnName("acknowledged_at");
            entity.Property(x => x.AcknowledgedByAdminId).HasColumnName("acknowledged_by_admin_id");
            entity.Property(x => x.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(x => x.ResolvedByAdminId).HasColumnName("resolved_by_admin_id");
            entity.Property(x => x.CreatedOnUtc).HasColumnName("created_at");
            entity.Property(x => x.ModifiedOnUtc).HasColumnName("updated_at");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            entity.Property(x => x.DeletedBy).HasColumnName("deleted_by");
            entity.Ignore(x => x.CreatedBy);
            entity.Ignore(x => x.ModifiedBy);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker
            .Entries()
            .Where(e => e.Entity is IAuditable && (e.State == EntityState.Added || e.State == EntityState.Modified));

        foreach (var entityEntry in entries)
        {
            var auditable = (IAuditable)entityEntry.Entity;
            if (entityEntry.State == EntityState.Added)
            {
                if (auditable.CreatedOnUtc == default)
                {
                    auditable.CreatedOnUtc = DateTime.UtcNow;
                }

                if (auditable.ModifiedOnUtc is null)
                {
                    auditable.ModifiedOnUtc = DateTime.UtcNow;
                }
            }
            else
            {
                auditable.ModifiedOnUtc = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
