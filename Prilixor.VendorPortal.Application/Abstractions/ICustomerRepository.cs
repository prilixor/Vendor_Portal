using Prilixor.VendorPortal.Domain.Customers;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.VendorPortal.Application.Customers;
using Prilixor.VendorPortal.Application.Onboarding;

namespace Prilixor.VendorPortal.Application.Abstractions;

public enum ExtensionPaymentApplyResult
{
    Applied,
    AlreadyPaid,
    NotPayable,
}

public interface ICustomerRepository
{
    Task<Customer?> GetCustomerByIdAsync(Guid customerId, CancellationToken cancellationToken);
    Task<Customer?> GetCustomerByEmailAsync(string email, CancellationToken cancellationToken);
    Task<Customer?> GetCustomerByPhoneAsync(string phone, CancellationToken cancellationToken);
    Task<Customer?> GetCustomerByEmailVerificationTokenAsync(string token, CancellationToken cancellationToken);
    Task AddCustomerAsync(Customer customer, CancellationToken cancellationToken);
    Task UpdateCustomerAsync(Customer customer, CancellationToken cancellationToken);
    Task<int> CountOpenOrdersForCustomerAsync(Guid customerId, CancellationToken cancellationToken);
    Task<int> CountOpenOrdersForVendorAsync(Guid vendorId, CancellationToken cancellationToken);

    Task<List<CustomerAddress>> GetCustomerAddressesAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerAddress?> GetCustomerAddressByIdAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken);
    Task AddCustomerAddressAsync(CustomerAddress address, CancellationToken cancellationToken);
    Task UpdateCustomerAddressAsync(CustomerAddress address, CancellationToken cancellationToken);

    Task<List<CustomerCatalogListingDto>> GetPublicCatalogListingsAsync(string? categoryFilter, string? search, Guid? customerId, CancellationToken cancellationToken);
    Task<CustomerCatalogListingSummariesResult> SearchPublicCatalogListingSummariesAsync(
        CustomerCatalogListingSummaryQuerySpec spec,
        CancellationToken cancellationToken);
    Task<List<CustomerCatalogListingDto>> GetRelatedCatalogListingsAsync(Guid listingId, int limit, Guid? customerId, CancellationToken cancellationToken);
    Task<VendorProductListingAggregate?> GetListingForCustomerAsync(Guid listingId, CancellationToken cancellationToken);
    Task<List<VendorProductListingAggregate>> GetCandidateListingsByProductIdAsync(Guid productId, CancellationToken cancellationToken);

    Task AddCustomerRentalOrderAsync(CustomerRentalOrder order, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderWithListing>> GetCustomerOrdersAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerOrderListResult> SearchCustomerOrderSummariesAsync(CustomerOrderListQuerySpec spec, CancellationToken cancellationToken);
    Task<List<CustomerOrderDto>> GetCustomerOrderGroupAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<CustomerNotificationListResult> SearchCustomerNotificationSummariesAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> CountUnreadCustomerNotificationsAsync(Guid customerId, CancellationToken cancellationToken);
    Task<HashSet<Guid>> GetExistingExpiringNotificationOrderIdsAsync(Guid customerId, IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
    Task<CustomerDashboardSummaryDto> GetCustomerDashboardSummaryAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerExpirationListResult> SearchCustomerExpirationSummariesAsync(Guid customerId, int withinDays, int page, int pageSize, CancellationToken cancellationToken);
    Task<CustomerRentalOrderWithListing?> GetCustomerOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<CustomerRentalOrderWithListing?> GetCustomerOrderByNumberAsync(Guid customerId, string orderNumber, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderWithListing>> GetVendorOrdersAsync(Guid vendorId, string? status, CancellationToken cancellationToken);
    Task<VendorOrderListResult> SearchVendorOrderSummariesAsync(VendorOrderListQuerySpec spec, CancellationToken cancellationToken);
    Task<List<VendorOrderDto>> GetVendorOrderGroupAsync(Guid vendorId, Guid orderId, CancellationToken cancellationToken);
    Task<VendorExpirationListResult> SearchVendorExpirationSummariesAsync(Guid vendorId, int withinDays, string? search, int page, int pageSize, CancellationToken cancellationToken);
    Task<VendorDispatchOfferListResult> SearchVendorDispatchOfferSummariesAsync(Guid vendorId, string? search, string? orderType, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> CountPendingVendorDispatchOffersAsync(Guid vendorId, CancellationToken cancellationToken);
    Task<VendorDashboardOrderStats> GetVendorDashboardOrderStatsAsync(Guid vendorId, CancellationToken cancellationToken);
    Task<CustomerRentalOrderWithListing?> GetVendorOrderAsync(Guid vendorId, Guid orderId, CancellationToken cancellationToken);
    Task<CustomerRentalOrderWithListing?> GetCustomerOrderByIdAsync(Guid orderId, CancellationToken cancellationToken);
    Task<CustomerRentalOrder?> GetCustomerOrderEntityByIdAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Quantity already promised on this listing by unpaid drafts and paid orders still waiting for a vendor.
    /// Those orders do not reduce inventory until a vendor accepts, so checkout must count them or the last unit can be sold twice.
    /// </summary>
    Task<int> SumOpenOrderQuantityAsync(Guid listingId, Guid? productVariantId, CancellationToken cancellationToken);

    /// <summary>Units held as reserved after a vendor accepted the order and before it becomes active.</summary>
    Task<int> SumReservedOrderQuantityAsync(Guid listingId, CancellationToken cancellationToken);

    /// <summary>Units currently out on active rentals for this listing.</summary>
    Task<int> SumRentedOrderQuantityAsync(Guid listingId, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderWithListing>> GetAllCustomerOrdersForAdminAsync(CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderWithListing>?> GetCustomerOrderGroupForAdminAsync(Guid orderId, CancellationToken cancellationToken);
    Task<AdminOrderListResult> SearchAdminOrderSummariesAsync(AdminOrderListQuerySpec spec, CancellationToken cancellationToken);
    Task<int> CountCriticalAdminOrdersAsync(CancellationToken cancellationToken);
    Task<bool> OrderNumberExistsAsync(string orderNumber, CancellationToken cancellationToken);
    
    Task AddCustomerRentalOrderExtensionAsync(CustomerRentalOrderExtension extension, CancellationToken cancellationToken);
    Task<CustomerRentalOrderExtension?> GetCustomerRentalOrderExtensionByIdAsync(Guid extensionId, CancellationToken cancellationToken);
    Task UpdateCustomerRentalOrderExtensionAsync(CustomerRentalOrderExtension extension, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderExtension>> GetPendingCustomerRentalOrderExtensionsAsync(Guid orderId, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderExtension>> GetOpenCustomerRentalOrderExtensionsAsync(Guid orderId, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderExtension>> GetCustomerExtensionHistoryAsync(Guid orderId, CancellationToken cancellationToken);
    Task<ExtensionPaymentApplyResult> ApplyPaidRentalExtensionAsync(Guid extensionId, Guid checkoutSessionId, string? razorpayPaymentId, decimal vendorCredit, CancellationToken cancellationToken);
    Task<List<Guid>> GetOrderIdsWithDuplicatePendingExtensionsAsync(CancellationToken cancellationToken);

    Task AddCustomerRentalOrderBuyoutAsync(CustomerRentalOrderBuyout buyout, CancellationToken cancellationToken);
    Task<CustomerRentalOrderBuyout?> GetCustomerRentalOrderBuyoutByIdAsync(Guid buyoutId, CancellationToken cancellationToken);
    Task UpdateCustomerRentalOrderBuyoutAsync(CustomerRentalOrderBuyout buyout, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderBuyout>> GetPendingCustomerRentalOrderBuyoutsAsync(Guid orderId, CancellationToken cancellationToken);

    Task AddOrderReturnAsync(CustomerOrderReturn row, CancellationToken cancellationToken);
    Task<CustomerOrderReturn?> GetOrderReturnByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);
    Task UpdateOrderReturnAsync(CustomerOrderReturn row, CancellationToken cancellationToken);
    void DetachOrderReturn(CustomerOrderReturn row);
    Task<bool> TryClaimDepositRefundAsync(Guid returnId, CancellationToken cancellationToken);
    Task<Dictionary<Guid, OrderReturnDto>> GetOrderReturnDtosByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
    Task<decimal> SumRefundedAmountForCheckoutSessionAsync(
        Guid checkoutSessionId,
        CancellationToken cancellationToken,
        Guid? excludeCancellationRefundId = null);
    Task<int> CountPendingDepositRefundsAsync(CancellationToken cancellationToken);
    Task<List<PendingDepositRefundRow>> ListPendingDepositRefundsAsync(int take, CancellationToken cancellationToken);

    Task AddOrderCancellationRefundAsync(CustomerOrderCancellationRefund row, CancellationToken cancellationToken);
    Task<CustomerOrderCancellationRefund?> GetOrderCancellationRefundByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);
    Task UpdateOrderCancellationRefundAsync(CustomerOrderCancellationRefund row, CancellationToken cancellationToken);
    void DetachOrderCancellationRefund(CustomerOrderCancellationRefund row);
    Task<bool> TryClaimCancellationRefundAsync(Guid refundId, decimal chargeAmount, string? chargeReason, decimal refundAmount, CancellationToken cancellationToken);
    Task<bool> TrySettleCancellationRefundAsync(Guid refundId, decimal chargeAmount, string? chargeReason, CancellationToken cancellationToken);
    /// <summary>Who cancelled each order and why (only cancelled orders that have a recorded reason).</summary>
    Task<Dictionary<Guid, OrderCancelInfoDto>> GetOrderCancelInfosByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    Task<Dictionary<Guid, OrderCancellationRefundDto>> GetOrderCancellationRefundDtosByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
    Task<int> CountPendingCancellationRefundsAsync(CancellationToken cancellationToken);
    Task<List<PendingCancellationRefundRow>> ListPendingCancellationRefundsAsync(int take, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrder>> ListPaidClosedOrdersMissingCancellationRefundAsync(int take, CancellationToken cancellationToken);
    Task<List<CustomerCheckoutSession>> GetPaidExtensionSessionsAsync(Guid orderId, CancellationToken cancellationToken);
    
    Task<List<PendingContinuationAggregate>> GetAllPendingContinuationsForAdminAsync(CancellationToken cancellationToken);
    Task<(List<PendingContinuationAggregate> Items, int TotalCount)> SearchPendingContinuationsForAdminPagedAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    
    Task AddCustomerRentalOrderAssetAsync(CustomerRentalOrderAsset asset, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrderAsset>> GetCustomerRentalOrderAssetsAsync(Guid customerOrderId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, List<string>>> GetCustomerOrderAssetTagsByOrderIdsAsync(IEnumerable<Guid> orderIds, CancellationToken cancellationToken);
    Task RemoveCustomerRentalOrderAssetAsync(CustomerRentalOrderAsset asset, CancellationToken cancellationToken);
    Task<CustomerRentalOrderWithListing?> GetActiveCustomerOrderForAssetAsync(Guid assetId, CancellationToken cancellationToken);

    Task AddCustomerOrderPrescriptionFileAsync(CustomerOrderPrescriptionFile file, CancellationToken cancellationToken);
    Task<List<CustomerOrderPrescriptionFile>> GetCustomerOrderPrescriptionFilesAsync(Guid customerOrderId, CancellationToken cancellationToken);
    Task<CustomerOrderPrescriptionFile?> GetCustomerOrderPrescriptionFileByIdAsync(Guid customerOrderId, Guid fileId, CancellationToken cancellationToken);
    Task UpdateCustomerOrderPrescriptionFileAsync(CustomerOrderPrescriptionFile file, CancellationToken cancellationToken);
    Task<int> CountCustomerOrderPrescriptionFilesAsync(Guid customerOrderId, CancellationToken cancellationToken);

    Task AddCustomerOrderImageAsync(CustomerOrderImage image, CancellationToken cancellationToken);
    Task<List<CustomerOrderImage>> GetCustomerOrderImagesAsync(Guid customerOrderId, CancellationToken cancellationToken);
    Task<CustomerOrderImage?> GetCustomerOrderImageByIdAsync(Guid customerOrderId, Guid imageId, CancellationToken cancellationToken);
    Task UpdateCustomerOrderImageAsync(CustomerOrderImage image, CancellationToken cancellationToken);
    Task<int> CountCustomerOrderImagesAsync(Guid customerOrderId, CancellationToken cancellationToken);

    Task AddCustomerOrderImageRequestAsync(CustomerOrderImageRequest request, CancellationToken cancellationToken);
    Task<CustomerOrderImageRequest?> GetOpenCustomerOrderImageRequestAsync(Guid customerOrderId, CancellationToken cancellationToken);
    Task<CustomerOrderImageRequest?> GetCustomerOrderImageRequestByIdAsync(Guid requestId, CancellationToken cancellationToken);
    Task UpdateCustomerOrderImageRequestAsync(CustomerOrderImageRequest request, CancellationToken cancellationToken);
    Task<List<CustomerOrderImage>> GetCustomerOrderImagesByRequestIdAsync(Guid requestId, CancellationToken cancellationToken);
    Task<int> CountCustomerOrderImagesByRequestIdAsync(Guid requestId, CancellationToken cancellationToken);
    Task AddCustomerOrderImageRequestOptionAsync(CustomerOrderImageRequestOption option, CancellationToken cancellationToken);
    Task<List<CustomerOrderImageRequestOption>> GetCustomerOrderImageRequestOptionsAsync(Guid requestId, CancellationToken cancellationToken);
    Task<CustomerOrderImageRequestOption?> GetCustomerOrderImageRequestOptionByIdAsync(Guid requestId, Guid optionId, CancellationToken cancellationToken);
    Task UpdateCustomerOrderImageRequestOptionAsync(CustomerOrderImageRequestOption option, CancellationToken cancellationToken);
    Task<int> CountCustomerOrderImagesByOptionIdAsync(Guid optionId, CancellationToken cancellationToken);

    Task UpdateCustomerRentalOrderAsync(CustomerRentalOrder order, CancellationToken cancellationToken);
    Task AddCustomerOrderVendorOfferAsync(CustomerOrderVendorOffer offer, CancellationToken cancellationToken);
    Task<List<CustomerOrderVendorOffer>> GetCustomerOrderVendorOffersAsync(Guid customerOrderId, CancellationToken cancellationToken);
    Task<CustomerOrderVendorOffer?> GetCustomerOrderVendorOfferAsync(Guid customerOrderId, Guid vendorId, CancellationToken cancellationToken);
    Task<List<CustomerOrderVendorOffer>> GetPendingVendorOffersAsync(Guid vendorId, CancellationToken cancellationToken);
    Task UpdateCustomerOrderVendorOfferAsync(CustomerOrderVendorOffer offer, CancellationToken cancellationToken);
    Task<List<Guid>> GetAwaitingOrderIdsWithExpiredPendingOffersAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task<List<ClosedVendorOfferNotice>> ExpireOpenOffersOnClosedOrdersAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrder>> GetSiblingCheckoutOrdersAsync(Guid customerId, string orderNumber, Guid exceptOrderId, CancellationToken cancellationToken);
    Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForCustomerAsync(Guid customerId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken);
    Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForVendorAsync(Guid vendorId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken);
    Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForAdminAsync(DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken);
    Task<AdminExpirationListResult> SearchAdminExpirationSummariesAsync(AdminExpirationListQuerySpec spec, CancellationToken cancellationToken);
    Task<int> CountAdminExpirationGroupsAsync(int withinDays, CancellationToken cancellationToken);

    Task<List<CustomerNotification>> GetCustomerNotificationsAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerNotification?> GetCustomerNotificationByIdAsync(Guid customerId, Guid notificationId, CancellationToken cancellationToken);
    Task AddCustomerNotificationAsync(CustomerNotification notification, CancellationToken cancellationToken);

    /// <summary>Removes the "awaiting payment / Payment due" alerts of an order once it is paid or cancelled. Caller saves.</summary>
    Task RemoveAwaitingPaymentNotificationsAsync(Guid orderId, CancellationToken cancellationToken);
    Task<int> MarkAllCustomerNotificationsReadAsync(Guid customerId, CancellationToken cancellationToken);

    Task<CustomerNotificationPreference?> GetCustomerNotificationPreferenceAsync(Guid customerId, CancellationToken cancellationToken);
    Task AddCustomerNotificationPreferenceAsync(CustomerNotificationPreference preference, CancellationToken cancellationToken);
    Task UpdateCustomerNotificationPreferenceAsync(CustomerNotificationPreference preference, CancellationToken cancellationToken);

    Task<List<ChatSession>> GetCustomerChatSessionsAsync(Guid customerId, CancellationToken cancellationToken);
    Task<List<ChatSession>> GetVendorChatSessionsAsync(Guid vendorId, CancellationToken cancellationToken);
    Task<List<ChatSession>> GetAdminChatSessionsAsync(CancellationToken cancellationToken);
    Task<(List<ChatSession> Items, int TotalCount)> SearchAdminChatSessionsPagedAsync(
        string? searchTerm,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        bool unreadOnly = false);
    Task<ChatSession?> GetChatSessionAsync(Guid customerId, Guid vendorId, Guid? orderId, CancellationToken cancellationToken);
    Task<ChatSession?> GetAdminChatSessionForOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<ChatSession?> GetChatSessionByIdAsync(Guid sessionId, CancellationToken cancellationToken);
    Task AddChatSessionAsync(ChatSession session, CancellationToken cancellationToken);
    Task UpdateChatSessionAsync(ChatSession session, CancellationToken cancellationToken);
    Task<List<ChatMessage>> GetChatMessagesAsync(Guid sessionId, CancellationToken cancellationToken);
    Task AddChatMessageAsync(ChatMessage message, CancellationToken cancellationToken);
    /// <summary>Unread messages in a session from the given sender type.</summary>
    Task<int> CountUnreadChatMessagesAsync(Guid sessionId, string senderType, CancellationToken cancellationToken);
    /// <summary>Total unread Customer→Admin messages across all BlinksMed support sessions.</summary>
    Task<int> CountUnreadAdminInboxMessagesAsync(CancellationToken cancellationToken);
    Task<Dictionary<Guid, int>> GetUnreadChatCountsBySessionAsync(
        IReadOnlyCollection<Guid> sessionIds,
        string senderType,
        CancellationToken cancellationToken);
    /// <summary>Marks messages from <paramref name="senderType"/> as read in the session.</summary>
    Task<int> MarkChatMessagesReadAsync(Guid sessionId, string senderType, CancellationToken cancellationToken);
    Task<string?> GetVendorBusinessNameAsync(Guid vendorId, CancellationToken cancellationToken);

    Task<bool> HasActiveOrdersForListingAsync(Guid listingId, CancellationToken cancellationToken);

    Task<List<CustomerFavorite>> GetCustomerFavoritesAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerFavorite?> GetCustomerFavoriteAsync(Guid customerId, Guid vendorProductListingId, CancellationToken cancellationToken);
    Task AddCustomerFavoriteAsync(CustomerFavorite favorite, CancellationToken cancellationToken);
    Task RemoveCustomerFavoriteAsync(CustomerFavorite favorite, CancellationToken cancellationToken);
    Task<List<Guid>> GetCustomersByFavoriteListingAsync(Guid vendorProductListingId, CancellationToken cancellationToken);
    Task<Dictionary<Guid, int>> GetFavoriteCountsByListingsAsync(List<Guid> listingIds, CancellationToken cancellationToken);
    Task<Dictionary<Guid, int>> GetFavoriteCountsByProductsAsync(CancellationToken cancellationToken);
    Task<Dictionary<Guid, int>> GetFavoriteCountsForProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);

    Task<List<AdminCustomerListItemDto>> SearchCustomersForAdminAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> CountCustomersForAdminAsync(string? search, CancellationToken cancellationToken);
    Task<AdminCustomerDetailDto?> GetCustomerDetailForAdminAsync(Guid customerId, int ordersPage, int ordersPageSize, CancellationToken cancellationToken);
    Task<List<AdminOrderableListingDto>> SearchOrderableListingsForAdminAsync(
        string? search, int take, bool? isChemical, CancellationToken cancellationToken);

    // --- Medical Directory (Admin-owned doctors + hospitals) ---
    Task<Prilixor.VendorPortal.Domain.Common.Doctor?> GetDoctorByIdAsync(Guid doctorId, CancellationToken cancellationToken);
    Task<Prilixor.VendorPortal.Domain.Common.Doctor?> GetDoctorByUniqueCodeAsync(string uniqueCode, CancellationToken cancellationToken);
    Task<Prilixor.VendorPortal.Domain.Common.Doctor?> FindDoctorByEmailAsync(string email, Guid? excludeDoctorId, CancellationToken cancellationToken);
    Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> SearchDoctorsAsync(string searchTerm, CancellationToken cancellationToken);
    Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> ListDoctorsForAdminAsync(string? searchTerm, bool? isActive, CancellationToken cancellationToken);
    Task<List<(Guid Id, string FullName, string UniqueCode, string? Specialization, string Email)>> ListDoctorOptionsForAdminAsync(
        string? searchTerm,
        bool? isActive,
        CancellationToken cancellationToken);
    Task<(List<Prilixor.VendorPortal.Domain.Common.Doctor> Items, int TotalCount)> SearchDoctorsForAdminPagedAsync(
        string? searchTerm,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task AddDoctorAsync(Prilixor.VendorPortal.Domain.Common.Doctor doctor, CancellationToken cancellationToken);
    Task UpdateDoctorAsync(Prilixor.VendorPortal.Domain.Common.Doctor doctor, CancellationToken cancellationToken);
    Task SoftDeleteDoctorAsync(Guid doctorId, Guid? deletedBy, CancellationToken cancellationToken);
    Task<int> CountDoctorsEnrolledInYearAsync(string yearYy, CancellationToken cancellationToken);
    Task SetDoctorHospitalLinksAsync(Guid doctorId, IReadOnlyList<Guid> hospitalIds, CancellationToken cancellationToken);
    Task<List<Prilixor.VendorPortal.Domain.Common.Hospital>> GetHospitalsForDoctorAsync(Guid doctorId, CancellationToken cancellationToken);

    Task<Prilixor.VendorPortal.Domain.Common.Hospital?> GetHospitalByIdAsync(Guid hospitalId, CancellationToken cancellationToken);
    Task<List<Prilixor.VendorPortal.Domain.Common.Hospital>> ListHospitalsForAdminAsync(string? searchTerm, bool? isActive, CancellationToken cancellationToken);
    Task<List<(Guid Id, string Name, string? City, string? State, string? AddressLine1)>> ListHospitalOptionsForAdminAsync(
        string? searchTerm,
        bool? isActive,
        CancellationToken cancellationToken);
    Task<(List<Prilixor.VendorPortal.Domain.Common.Hospital> Items, int TotalCount)> SearchHospitalsForAdminPagedAsync(
        string? searchTerm,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task AddHospitalAsync(Prilixor.VendorPortal.Domain.Common.Hospital hospital, CancellationToken cancellationToken);
    Task UpdateHospitalAsync(Prilixor.VendorPortal.Domain.Common.Hospital hospital, CancellationToken cancellationToken);
    Task SoftDeleteHospitalAsync(Guid hospitalId, Guid? deletedBy, CancellationToken cancellationToken);
    Task SetHospitalDoctorLinksAsync(Guid hospitalId, IReadOnlyList<Guid> doctorIds, CancellationToken cancellationToken);
    Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> GetDoctorsForHospitalAsync(Guid hospitalId, CancellationToken cancellationToken);

    Task SaveCommonChangesAsync(CancellationToken cancellationToken);

    Task AddCheckoutSessionAsync(CustomerCheckoutSession session, CancellationToken cancellationToken);
    Task UpdateCheckoutSessionAsync(CustomerCheckoutSession session, CancellationToken cancellationToken);
    Task AddCheckoutSessionOrderAsync(CustomerCheckoutSessionOrder link, CancellationToken cancellationToken);
    Task<CustomerCheckoutSession?> GetCheckoutSessionByIdAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<CustomerCheckoutSession?> GetCheckoutSessionByRazorpayOrderIdAsync(string razorpayOrderId, CancellationToken cancellationToken);
    Task<CustomerCheckoutSession?> GetCheckoutSessionByAblePayOrderIdAsync(string ablePayOrderId, CancellationToken cancellationToken);
    Task<CustomerCheckoutSession?> GetCheckoutSessionByPaymentLinkIdAsync(string paymentLinkId, CancellationToken cancellationToken);
    Task<CustomerCheckoutSession?> GetOpenCheckoutSessionByReceiptAsync(string receipt, CancellationToken cancellationToken);
    Task<List<CustomerRentalOrder>> GetOrdersByCheckoutSessionIdAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Unpaid customer checkout drafts (status <c>awaiting_payment</c>) created before <paramref name="createdBeforeUtc"/>
    /// whose Razorpay session is still open. Admin payment links and rental extensions are excluded.
    /// </summary>
    Task<List<AbandonedCheckoutDraft>> ListAbandonedCheckoutDraftsAsync(
        DateTime createdBeforeUtc,
        int take,
        CancellationToken cancellationToken);

    Task<EmergencyListingSnapshot?> GetEmergencyListingSnapshotAsync(Guid listingId, CancellationToken cancellationToken);
    Task<CustomerOrderEmergency?> GetLatestOrderEmergencyAsync(Guid orderId, CancellationToken cancellationToken);
    Task<CustomerOrderEmergency?> GetActiveOrderEmergencyAsync(Guid orderId, CancellationToken cancellationToken);
    Task<CustomerOrderEmergency?> GetOrderEmergencyByIdAsync(Guid emergencyId, CancellationToken cancellationToken);
    Task AddOrderEmergencyAsync(CustomerOrderEmergency emergency, CancellationToken cancellationToken);
    /// <param name="status">null/all, open, acknowledged, resolved, or live (open + acknowledged).</param>
    Task<List<CustomerOrderEmergency>> ListRecentOrderEmergenciesAsync(int take, Guid? orderId, string? status, CancellationToken cancellationToken);
    Task<(List<CustomerOrderEmergency> Items, int TotalCount)> ListOrderEmergencyPageAsync(string? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<(int Open, int Acknowledged, int Resolved)> GetEmergencyStatusCountsAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Rental order row plus listing loaded from the vendor database (may be null if listing was removed).</summary>
public sealed record AbandonedCheckoutDraft(Guid OrderId, Guid CustomerId, Guid CheckoutSessionId);

public sealed record CustomerRentalOrderWithListing(
    CustomerRentalOrder Order,
    VendorProductListing? Listing,
    string? ListingPrimaryImageUrl,
    Prilixor.VendorPortal.Domain.Common.Doctor? Doctor = null,
    string? VariantDescription = null,
    decimal? GstPercent = null);

/// <summary>Listing row for customer browse (mapped from vendor listings).</summary>
public sealed record CustomerCatalogListingDto(
    Guid Id,
    string Title,
    string VendorName,
    decimal VendorRating,
    string ServiceAreaHint,
    string CategoryName,
    decimal DailyRent,
    decimal WeeklyRent,
    decimal MonthlyRent,
    decimal SecurityDeposit,
    bool PrescriptionRequired,
    bool DepositRequired,
    string ListingStatus,
    int AvailableQuantity,
    int ProductTotalAvailableQuantity,
    string AvailabilityStatus,
    string? PrimaryImageUrl,
    decimal? BuyPrice = null,
    bool IsRentEnabled = true,
    bool IsBuyEnabled = false,
    string? CasNumber = null,
    string? ChemicalFormula = null,
    decimal? PurityPercentage = null,
    decimal? MolecularWeight = null,
    string? BaseUnit = null,
    bool IsChemical = false,
    /// <summary>Highest active variant buy price (chemicals). Null when equal to BuyPrice or not applicable.</summary>
    decimal? MaxBuyPrice = null);

/// <summary>Listing + vendor + product loaded for checkout validation.</summary>
public sealed class VendorProductListingAggregate
{
    public Guid ListingId { get; init; }
    public Guid ProductId { get; init; }
    public Guid CategoryId { get; init; }
    public Guid VendorId { get; init; }
    public string VendorAccountStatus { get; init; } = string.Empty;
    public string? VendorBusinessName { get; init; }
    public decimal? VendorLatitude { get; init; }
    public decimal? VendorLongitude { get; init; }
    public string ListingTitle { get; init; } = string.Empty;
    public string ListingStatus { get; init; } = string.Empty;
    public decimal DailyRent { get; init; }
    public decimal WeeklyRent { get; init; }
    public decimal MonthlyRent { get; init; }
    public decimal SecurityDeposit { get; init; }
    public decimal? BuyPrice { get; init; }
    public decimal VendorDailyRent { get; init; }
    public decimal VendorWeeklyRent { get; init; }
    public decimal VendorMonthlyRent { get; init; }
    public decimal VendorSecurityDeposit { get; init; }
    public decimal? VendorBuyPrice { get; init; }
    public decimal GstPercent { get; init; }
    public bool IsRentEnabled { get; init; }
    public bool IsBuyEnabled { get; init; }
    /// <summary>True when the product's category is a chemical (drives buy-only + chemical spec display).</summary>
    public bool IsChemical { get; init; }
    public int ListingAvailableQuantity { get; init; }
    public bool CategoryPrescriptionRequired { get; init; }
    public bool CategoryDepositRequired { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<string> ImageUrls { get; init; } = [];
    /// <summary>Same order as <see cref="ImageUrls"/>; empty string when that slot has no generated thumb.</summary>
    public List<string> ImageThumbnailUrls { get; init; } = [];
    public List<Prilixor.VendorPortal.Application.Onboarding.ProductVariantDto> Variants { get; init; } = [];
    public List<Prilixor.VendorPortal.Application.Onboarding.ProductRentalPricingPlanDto> RentalPricingPlans { get; init; } = [];
    public Guid? InventoryId { get; init; }
    public int InventoryAvailable { get; init; }
    public int InventoryReserved { get; init; }
    public int InventoryTotal { get; init; }
    public int InventoryRented { get; init; }
    public string? CasNumber { get; init; }
    public string? ChemicalFormula { get; init; }
    public decimal? PurityPercentage { get; init; }
    public decimal? MolecularWeight { get; init; }
    public string? BaseUnit { get; init; }
    public string? SdsDocumentUrl { get; init; }
    public string? CoaDocumentUrl { get; init; }
    public List<Prilixor.VendorPortal.Application.Onboarding.ProductDocumentDto> Documents { get; init; } = [];
    public int InventoryBlocked { get; init; }
    /// <summary>Per-variant (SKU-level) available stock for this vendor listing.</summary>
    public List<VariantInventoryItem> VariantInventory { get; init; } = [];
    /// <summary>
    /// Customer-facing units for this catalog product across all public vendor listings
    /// (equipment: listing inventory; chemicals: sum of every packaging size).
    /// </summary>
    public int ProductTotalAvailableQuantity { get; init; }
    /// <summary>
    /// Packaging-size stock summed across all public vendor listings (1 Kg, 500 g, 1 Ltr, …).
    /// Empty for equipment.
    /// </summary>
    public List<VariantInventoryItem> MarketplaceVariantInventory { get; init; } = [];
}

/// <summary>Lightweight stock summary for one packaging size (SKU).</summary>
public sealed record VariantInventoryItem(
    Guid ProductVariantId,
    int AvailableQuantity);

public sealed record ExpiringOrderAggregate(
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    Guid VendorId,
    string VendorName,
    Guid ListingId,
    string ListingTitle,
    string Status,
    string OrderType,
    DateOnly EndDate,
    int DaysLeft,
    string? ListingPrimaryImageUrl = null
);

public sealed record PendingContinuationAggregate(
    Guid Id,
    Guid CustomerRentalOrderId,
    string OrderNumber,
    string CustomerName,
    string VendorName,
    string ListingTitle,
    decimal TotalAmount,
    DateTimeOffset CreatedOnUtc,
    string Type
);
