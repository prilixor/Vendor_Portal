import { apiClient, type ApiClientOptions } from "@/app/services/apiClient";

export interface CustomerCatalogListingApi {
  id: string;
  title: string;
  vendorName: string;
  vendorRating: number;
  serviceAreaHint: string;
  categoryName: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  listingStatus: string;
  availableQuantity: number;
  productTotalAvailableQuantity: number;
  availabilityStatus: "available" | "low_stock" | "out_of_stock" | string;
  primaryImageUrl?: string | null;
  buyPrice?: number;
  /** Highest chemical packaging buy price when sizes differ; omit when same as buyPrice. */
  maxBuyPrice?: number;
  isRentEnabled?: boolean;
  isBuyEnabled?: boolean;
  /** True when the listing's category is a chemical (buy-only + chemical spec display). */
  isChemical?: boolean;
  casNumber?: string;
  chemicalFormula?: string;
  purityPercentage?: number;
  molecularWeight?: number;
  baseUnit?: string;
  variants?: ProductVariantDto[];
  variantInventory?: { productVariantId: string; availableQuantity: number }[];
}

export interface ProductVariantDto {
  id: string;
  productId: string;
  sku: string;
  sizeValue: number;
  sizeUnit: string;
  vendorPrice?: number;
  buyPrice: number;
  isActive: boolean;
  /** Live per-size stock (only populated on the customer listing-detail response). */
  availableQuantity?: number;
}

export interface CustomerCatalogListingSummariesResult {
  items: CustomerCatalogListingApi[];
  totalCount: number;
  page: number;
  pageSize: number;
  allCount: number;
  categoryCounts: Record<string, number>;
}

export interface CustomerCatalogListingSummariesParams {
  search?: string;
  category?: string;
  isChemical?: boolean;
  stock?: "all" | "low_stock" | "out_of_stock";
  favoritesOnly?: boolean;
  page?: number;
  pageSize?: number;
}

export interface CustomerCatalogCategoryApi {
  id: string;
  categoryName: string;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  installationRequired: boolean;
  isActive: boolean;
  /** True for chemical categories (used to filter pills by Equipment vs Chemicals tab). */
  isChemical?: boolean;
}

export type RentalDiscountType = "none" | "fixed" | "percentage";

export interface RentalPricingPlanDto {
  id: string;
  productId: string;
  durationLabel: string;
  durationDays: number;
  normalPrice: number;
  discountType: RentalDiscountType;
  discountValue: number;
  finalRentalPrice: number;
  isRecommended: boolean;
  isActive: boolean;
  sortOrder: number;
  billingCycles?: number;
  rentalDurationIconId?: string | null;
  iconUrl?: string | null;
  iconThumbnailUrl?: string | null;
  valueTier?: string | null;
  iconName?: string | null;
  discountAmount?: number;
  isAutomatic?: boolean;
}

export interface RentalDurationIconDto {
  id: string;
  name: string;
  valueTier: string;
  imageUrl: string;
  thumbnailUrl?: string | null;
  sortOrder: number;
  isActive: boolean;
  imageStorageKey?: string | null;
  thumbnailStorageKey?: string | null;
}

export interface CustomerListingDetailApi {
  id: string;
  title: string;
  vendorName: string;
  vendorRating: number;
  serviceAreaHint: string;
  categoryName: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  listingStatus: string;
  availableQuantity: number;
  /** Combined stock across vendors for this catalog product. */
  productTotalAvailableQuantity?: number;
  availabilityStatus: "available" | "low_stock" | "out_of_stock" | string;
  description: string;
  imageUrls: string[];
  /** Same order as imageUrls; empty string when that slot has no generated thumb. */
  imageThumbnailUrls?: string[];
  buyPrice?: number;
  isRentEnabled?: boolean;
  isBuyEnabled?: boolean;
  /** True when the listing's category is a chemical (buy-only + chemical spec display). */
  isChemical?: boolean;
  casNumber?: string;
  chemicalFormula?: string;
  purityPercentage?: number;
  molecularWeight?: number;
  baseUnit?: string;
  sdsDocumentUrl?: string;
  coaDocumentUrl?: string;
  documents?: Array<{
    id: string;
    documentType: string;
    fileUrl: string;
  }>;
  variants?: ProductVariantDto[];
  variantInventory?: { productVariantId: string; availableQuantity: number }[];
  /** Active admin-configured duration plans (prefer over week/month steppers when present). */
  rentalPricingPlans?: RentalPricingPlanDto[];
}

export interface CustomerProfileApi {
  id: string;
  email?: string | null;
  fullName: string;
  phone?: string | null;
  isPhoneVerified?: boolean;
  isEmailVerified?: boolean;
  profilePhotoUrl?: string | null;
}

export interface CustomerAddressApi {
  id: string;
  label?: string | null;
  line1: string;
  city: string;
  state: string;
  postal: string;
  latitude?: number | null;
  longitude?: number | null;
  isDefault: boolean;
}

export interface CustomerGstLineApi {
  gstPercent: number;
  gstAmount: number;
}

export interface CustomerOrderQuoteApi {
  subtotalAmount: number;
  depositAmount: number;
  serviceFeeAmount: number;
  distanceFeeAmount: number;
  expressFeeAmount: number;
  gstAmount: number;
  /** One row per GST slab. A mixed cart lists 12% and 18% separately. */
  gstLines?: CustomerGstLineApi[];
  totalAmount: number;
  discountAmount?: number;
  discountCode?: string | null;
  discountMessage?: string | null;
  publicDiscountCode?: string | null;
  publicDiscountLabel?: string | null;
  buySuggestions: Array<{
    listingId: string;
    listingTitle: string;
    rentAmount: number;
    buyAmount: number;
    savingsAmount: number;
  }>;
  razorpayTestMode?: boolean;
  ablePayTestMode?: boolean;
}

export interface CustomerOrderApi {
  id: string;
  orderNumber: string;
  listingId: string;
  listingTitle: string;
  vendorName: string;
  vendorId: string;
  status: string;
  startDate?: string | null;
  endDate?: string | null;
  totalAmount: number;
  depositAmount: number;
  serviceFeeAmount: number;
  distanceFeeAmount: number;
  expressFeeAmount: number;
  gstAmount: number;
  orderType: string;
  quantity: number;
  rentalDays: number;
  rentalPeriodUnit?: "day" | "week" | "month";
  listingPrimaryImageUrl?: string | null;
  /** Alias some responses may use; prefer listingPrimaryImageUrl. */
  primaryImageUrl?: string | null;
  productVariantId?: string | null;
  doctorId?: string;
  doctorName?: string;
  doctorSpecialization?: string;
  doctorUniqueCode?: string;
  hospitalId?: string;
  hospitalName?: string;
  hospitalCity?: string;
  doctorContactNumber?: string;
  /** Snapshot when order used a duration pricing plan. */
  rentalPricingPlanId?: string | null;
  rentalDurationLabel?: string | null;
  rentalDurationDays?: number | null;
  rentalNormalPrice?: number | null;
  rentalDiscountType?: RentalDiscountType | string | null;
  rentalDiscountValue?: number | null;
  rentalFinalPrice?: number | null;
  discountCode?: string | null;
  discountAmount?: number;
  prescriptionFiles?: CustomerPrescriptionFileApi[] | null;
  /** True when the product category requires a prescription upload. */
  prescriptionRequired?: boolean;
  /** True only after a paid rental extension on this product line. */
  isExtended?: boolean;
  returnSettlement?: import("@/app/helpers/orderReturn").OrderReturnApi | null;
  cancellationRefund?: import("@/app/helpers/orderCancellation").OrderCancellationApi | null;
  cancelInfo?: import("@/app/helpers/orderCancellation").OrderCancelInfoApi | null;
}

export interface CustomerPrescriptionFileApi {
  id: string;
  orderId: string;
  fileUrl: string;
  originalFileName?: string | null;
  contentType?: string | null;
  sortOrder: number;
  uploadSource?: string;
  createdAt: string;
}

export interface CustomerOrderImageApi {
  id: string;
  orderId: string;
  requestId?: string | null;
  optionId?: string | null;
  fileUrl: string;
  thumbnailUrl?: string | null;
  originalFileName?: string | null;
  contentType?: string | null;
  sortOrder: number;
  createdAt: string;
}

export interface CustomerOrderImageOptionApi {
  id: string;
  optionNumber: number;
  label: string;
  description?: string | null;
  images: CustomerOrderImageApi[];
}

export interface CustomerOrderImageRequestApi {
  id: string;
  orderId: string;
  vendorId: string;
  status: string;
  message: string;
  requestedAt: string;
  images: CustomerOrderImageApi[];
  options?: CustomerOrderImageOptionApi[];
  optionCount?: number;
  maxImagesPerOption?: number;
  maxDescriptionLength?: number;
  selectedOptionId?: string | null;
}

export interface ExtensionQuoteApi {
  additionalDays: number;
  newEndDate: string;
  extensionAmount: number;
  serviceFeeAmount: number;
  gstAmount: number;
  totalAmount: number;
  gstPercent?: number;
  /** Days already waiting on an open extension. The quote total includes these. */
  pendingDays?: number;
}

export interface CustomerExtensionApi {
  extensionId: string;
  status: string;
  additionalDays: number;
  extensionAmount: number;
  serviceFeeAmount: number;
  gstAmount: number;
  totalAmount: number;
  originalEndDate: string;
  newEndDate: string;
  gstPercent?: number;
}

export interface ExtensionPaymentApi {
  checkoutSessionId: string;
  razorpayKeyId: string;
  razorpayOrderId?: string | null;
  amount: number;
  currency: string;
  extensionId: string;
  orderId: string;
  paymentPageUrl?: string | null;
}

export interface BuyoutQuoteApi {
  baseBuyoutAmount: number;
  rentDeductionAmount: number;
  serviceFeeAmount: number;
  gstAmount: number;
  totalAmount: number;
  gstPercent?: number;
}

export interface HospitalApi {
  id: string;
  name: string;
  addressLine1?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  contactNumber?: string | null;
  isActive?: boolean;
}

export interface DoctorApi {
  id: string;
  fullName: string;
  uniqueCode: string;
  email?: string | null;
  specialization?: string | null;
  contactNumber?: string | null;
  isActive: boolean;
  publicPageUrl?: string | null;
  hospitals?: HospitalApi[] | null;
}

export interface CartLinePayload {
  listingId: string;
  quantity: number;
  rentalDays: number;
  rentalPeriodUnit?: "day" | "week" | "month";
  orderType?: "rent" | "buy";
  productVariantId?: string;
  /** Optional Admin-curated doctor reference (Unique ID lookup). */
  doctorId?: string;
  hasPrescriptionFile?: boolean;
  rentalPricingPlanId?: string;
  /** ISO date YYYY-MM-DD when using a duration pricing plan. */
  rentalStartDate?: string;
}

export interface VariantStockSuggestionApi {
  productVariantId: string;
  sku: string;
  sizeValue: number;
  sizeUnit: string;
  buyPrice: number;
  availableQuantity: number;
}

export interface PlaceCustomerOrdersResultApi {
  placedOrders: CustomerOrderApi[];
  failedLines: Array<{
    listingId: string;
    quantity: number;
    rentalDays: number;
    orderType: string;
    reasonCode: string;
    message: string;
    variantSuggestions?: VariantStockSuggestionApi[] | null;
  }>;
}

export interface CustomerCheckoutApi {
  checkoutSessionId: string;
  razorpayKeyId: string;
  razorpayOrderId?: string | null;
  amount: number;
  currency: string;
  paymentLinkUrl?: string | null;
  orders: CustomerOrderApi[];
  failedLines: PlaceCustomerOrdersResultApi["failedLines"];
}

export interface CustomerNotificationApi {
  id: string;
  title: string;
  body: string;
  notificationType: string;
  relatedOrderId?: string | null;
  createdAt: string;
  readAt?: string | null;
}

export interface CustomerNotificationsMarkAllReadApi {
  updatedCount: number;
}

export interface ExpiringOrderApi {
  orderId: string;
  orderNumber: string;
  customerName: string;
  vendorName: string;
  listingTitle: string;
  status: string;
  orderType: string;
  endDate: string;
  daysLeft: number;
  listingPrimaryImageUrl?: string | null;
}

export interface CustomerOrderListResult {
  items: CustomerOrderApi[];
  totalCount: number;
  page: number;
  pageSize: number;
  statusCounts: Record<string, number>;
}

export interface CustomerNotificationListResult {
  items: CustomerNotificationApi[];
  totalCount: number;
  unreadCount: number;
  page: number;
  pageSize: number;
}

export interface CustomerDashboardActivityApi {
  status: string;
  orderNumber: string;
  listingTitle: string;
}

export interface CustomerDashboardSummaryApi {
  activeRentals: number;
  activeTotal: number;
  upcomingDeliveries: number;
  inStockListings: number;
  outOfStockListings: number;
  recentActivity: CustomerDashboardActivityApi[];
}

export interface CustomerExpirationGroupApi {
  baseOrderNumber: string;
  items: ExpiringOrderApi[];
}

export interface CustomerExpirationListResult {
  items: CustomerExpirationGroupApi[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface IndianStateLookupApi {
  name: string;
  iso2: string;
}

export interface IndianCityLookupApi {
  name: string;
}

function catalogQuery(category?: string, search?: string): string {
  const qs = new URLSearchParams();
  if (category?.trim()) qs.set("category", category.trim());
  if (search?.trim()) qs.set("search", search.trim());
  const q = qs.toString();
  return q ? `?${q}` : "";
}

export const customerApi = {
  getCatalogCategories(): Promise<CustomerCatalogCategoryApi[]> {
    return apiClient.get<CustomerCatalogCategoryApi[]>("/customers/catalog/categories");
  },

  getCatalogListings(category?: string, search?: string): Promise<CustomerCatalogListingApi[]> {
    return apiClient.get<CustomerCatalogListingApi[]>(`/customers/catalog/listings${catalogQuery(category, search)}`);
  },

  getCatalogListingSummaries(params: CustomerCatalogListingSummariesParams = {}): Promise<CustomerCatalogListingSummariesResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.category?.trim()) qs.set("category", params.category.trim());
    if (params.isChemical != null) qs.set("isChemical", String(params.isChemical));
    if (params.stock && params.stock !== "all") qs.set("stock", params.stock);
    if (params.favoritesOnly) qs.set("favoritesOnly", "true");
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 9));
    return apiClient.get<CustomerCatalogListingSummariesResult>(`/customers/catalog/listings/summaries?${qs.toString()}`);
  },

  getListingDetail(listingId: string): Promise<CustomerListingDetailApi> {
    return apiClient.get<CustomerListingDetailApi>(`/customers/catalog/listings/${encodeURIComponent(listingId)}`);
  },

  getRentalDurationIcons(): Promise<RentalDurationIconDto[]> {
    return apiClient.get<RentalDurationIconDto[]>("/customers/catalog/rental-duration-icons");
  },

  getProfile(): Promise<CustomerProfileApi> {
    return apiClient.get<CustomerProfileApi>("/customers/me/profile");
  },

  updateProfile(fullName: string, phone?: string, email?: string | null): Promise<CustomerProfileApi> {
    return apiClient.put<CustomerProfileApi>("/customers/me/profile", {
      fullName,
      phone: phone?.trim() || undefined,
      email: email?.trim() || undefined,
    });
  },

  uploadProfilePhoto(file: File): Promise<CustomerProfileApi> {
    const data = new FormData();
    data.append("file", file);
    return apiClient.postForm<CustomerProfileApi>("/customers/me/profile/photo", data);
  },

  deleteProfilePhoto(): Promise<CustomerProfileApi> {
    return apiClient.delete<CustomerProfileApi>("/customers/me/profile/photo");
  },

  getAddresses(): Promise<CustomerAddressApi[]> {
    return apiClient.get<CustomerAddressApi[]>("/customers/me/addresses");
  },

  addAddress(payload: {
    label?: string;
    line1: string;
    city: string;
    state: string;
    postal: string;
    latitude?: number;
    longitude?: number;
    setAsDefault: boolean;
  }): Promise<CustomerAddressApi> {
    return apiClient.post<CustomerAddressApi>("/customers/me/addresses", payload);
  },

  updateAddress(addressId: string, payload: {
    label?: string;
    line1: string;
    city: string;
    state: string;
    postal: string;
    latitude?: number;
    longitude?: number;
    setAsDefault: boolean;
  }): Promise<CustomerAddressApi> {
    return apiClient.put<CustomerAddressApi>(`/customers/me/addresses/${encodeURIComponent(addressId)}`, payload);
  },

  deleteAddress(addressId: string): Promise<void> {
    return apiClient.delete(`/customers/me/addresses/${encodeURIComponent(addressId)}`);
  },

  getDoctorByCode(uniqueCode: string): Promise<DoctorApi> {
    return apiClient.get<DoctorApi>(
      `/medical-directory/doctors/by-code/${encodeURIComponent(uniqueCode.trim())}`,
    );
  },

  searchDoctors(search?: string): Promise<DoctorApi[]> {
    const qs = search?.trim() ? `?search=${encodeURIComponent(search.trim())}` : "";
    return apiClient.get<DoctorApi[]>(`/medical-directory/doctors${qs}`);
  },

  getOrders(): Promise<CustomerOrderApi[]> {
    return apiClient.get<CustomerOrderApi[]>("/customers/me/orders");
  },

  getOrderSummaries(params: {
    search?: string;
    status?: string;
    from?: string;
    to?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<CustomerOrderListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.status && params.status !== "All") qs.set("status", params.status);
    if (params.from) qs.set("from", params.from);
    if (params.to) qs.set("to", params.to);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<CustomerOrderListResult>(`/customers/me/orders/summaries?${qs.toString()}`, options);
  },

  getOrder(orderId: string): Promise<CustomerOrderApi> {
    return apiClient.get<CustomerOrderApi>(`/customers/me/orders/${encodeURIComponent(orderId)}`);
  },

  getOrderGroup(orderId: string, options?: ApiClientOptions): Promise<CustomerOrderApi[]> {
    return apiClient.get<CustomerOrderApi[]>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/group`,
      options,
    );
  },

  getDashboardSummary(options?: ApiClientOptions): Promise<CustomerDashboardSummaryApi> {
    return apiClient.get<CustomerDashboardSummaryApi>("/customers/me/dashboard/summary", options);
  },

  placeOrders(payload: {
    customerAddressId?: string | null;
    deliveryOption: string;
    lines: CartLinePayload[];
    acceptedLegal?: boolean;
    acceptedPrescriptionLegal?: boolean;
    sourceSurface?: string;
  }): Promise<PlaceCustomerOrdersResultApi> {
    return apiClient.post<PlaceCustomerOrdersResultApi>("/customers/me/orders", {
      customerAddressId: payload.customerAddressId ?? undefined,
      deliveryOption: payload.deliveryOption,
      acceptedLegal: payload.acceptedLegal ?? false,
      acceptedPrescriptionLegal: payload.acceptedPrescriptionLegal ?? false,
      sourceSurface: payload.sourceSurface ?? "customer_web",
      lines: payload.lines.map((l) => ({
        listingId: l.listingId,
        quantity: l.quantity,
        rentalDays: l.rentalDays,
        rentalPeriodUnit: l.rentalPeriodUnit ?? "day",
        orderType: l.orderType ?? "rent",
        productVariantId: l.productVariantId,
        doctorId: l.doctorId || undefined,
        hasPrescriptionFile: l.hasPrescriptionFile || undefined,
        rentalPricingPlanId: l.rentalPricingPlanId || undefined,
        rentalStartDate: l.rentalStartDate || undefined,
      })),
    });
  },

  createCheckout(payload: {
    customerAddressId?: string | null;
    deliveryOption: string;
    lines: CartLinePayload[];
    acceptedLegal?: boolean;
    acceptedPrescriptionLegal?: boolean;
    sourceSurface?: string;
    discountCode?: string;
  }): Promise<CustomerCheckoutApi> {
    return apiClient.post<CustomerCheckoutApi>("/customers/me/payments/checkout", {
      customerAddressId: payload.customerAddressId ?? undefined,
      deliveryOption: payload.deliveryOption,
      acceptedLegal: payload.acceptedLegal ?? false,
      acceptedPrescriptionLegal: payload.acceptedPrescriptionLegal ?? false,
      sourceSurface: payload.sourceSurface ?? "customer_web",
      discountCode: payload.discountCode || undefined,
      lines: payload.lines.map((l) => ({
        listingId: l.listingId,
        quantity: l.quantity,
        rentalDays: l.rentalDays,
        rentalPeriodUnit: l.rentalPeriodUnit ?? "day",
        orderType: l.orderType ?? "rent",
        productVariantId: l.productVariantId,
        doctorId: l.doctorId || undefined,
        hasPrescriptionFile: l.hasPrescriptionFile || undefined,
        rentalPricingPlanId: l.rentalPricingPlanId || undefined,
        rentalStartDate: l.rentalStartDate || undefined,
      })),
    });
  },

  verifyCheckout(payload: {
    checkoutSessionId: string;
    razorpayOrderId: string;
    razorpayPaymentId: string;
    razorpaySignature: string;
  }): Promise<CustomerCheckoutApi> {
    return apiClient.post<CustomerCheckoutApi>("/customers/me/payments/verify", payload);
  },

  /** Reopen payment for an unpaid draft order (before it expires). */
  resumeCheckout(orderId: string): Promise<CustomerCheckoutApi> {
    return apiClient.post<CustomerCheckoutApi>(`/customers/me/orders/${orderId}/payments/resume`, {});
  },

  quoteOrders(payload: {
    customerAddressId?: string | null;
    deliveryOption: string;
    lines: CartLinePayload[];
    discountCode?: string;
  }): Promise<CustomerOrderQuoteApi> {
    return apiClient.post<CustomerOrderQuoteApi>("/customers/me/orders/quote", {
      customerAddressId: payload.customerAddressId ?? undefined,
      deliveryOption: payload.deliveryOption,
      discountCode: payload.discountCode || undefined,
      lines: payload.lines.map((l) => ({
        listingId: l.listingId,
        quantity: l.quantity,
        rentalDays: l.rentalDays,
        rentalPeriodUnit: l.rentalPeriodUnit ?? "day",
        orderType: l.orderType ?? "rent",
        productVariantId: l.productVariantId,
        doctorId: l.doctorId || undefined,
        rentalPricingPlanId: l.rentalPricingPlanId || undefined,
        rentalStartDate: l.rentalStartDate || undefined,
      })),
    });
  },

  cancelOrder(orderId: string): Promise<CustomerOrderApi> {
    return apiClient.patch<CustomerOrderApi>(`/customers/me/orders/${encodeURIComponent(orderId)}/cancel`, {});
  },

  async getOrderImageRequest(orderId: string): Promise<CustomerOrderImageRequestApi | null> {
    const row = await apiClient.get<CustomerOrderImageRequestApi | null | undefined>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/image-request`,
    );
    return row ?? null;
  },

  createOrderImageRequest(orderId: string): Promise<CustomerOrderImageRequestApi> {
    return apiClient.post<CustomerOrderImageRequestApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/image-request`,
      {},
    );
  },

  selectOrderImageOption(orderId: string, optionId: string): Promise<CustomerOrderImageRequestApi> {
    return apiClient.patch<CustomerOrderImageRequestApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/image-request/selection`,
      { optionId },
    );
  },

  quoteExtension(orderId: string, additionalDays: number): Promise<ExtensionQuoteApi> {
    return apiClient.post<ExtensionQuoteApi>(`/customers/me/orders/${encodeURIComponent(orderId)}/extensions/quote`, {
      additionalDays
    });
  },

  processExtension(orderId: string, additionalDays: number): Promise<void> {
    return apiClient.post<void>(`/customers/me/orders/${encodeURIComponent(orderId)}/extensions`, {
      additionalDays
    });
  },

  getOrderExtensions(orderId: string): Promise<CustomerExtensionApi[]> {
    return apiClient.get<CustomerExtensionApi[]>(`/customers/me/orders/${encodeURIComponent(orderId)}/extensions`);
  },

  startExtensionPayment(orderId: string, extensionId: string): Promise<ExtensionPaymentApi> {
    return apiClient.post<ExtensionPaymentApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/extensions/${encodeURIComponent(extensionId)}/pay`,
      {},
    );
  },

  verifyExtensionPayment(
    orderId: string,
    extensionId: string,
    payload: {
      checkoutSessionId: string;
      razorpayOrderId: string;
      razorpayPaymentId: string;
      razorpaySignature: string;
    },
  ): Promise<void> {
    return apiClient.post<void>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/extensions/${encodeURIComponent(extensionId)}/verify`,
      payload,
    );
  },

  quoteBuyout(orderId: string): Promise<BuyoutQuoteApi> {
    return apiClient.post<BuyoutQuoteApi>(`/customers/me/orders/${encodeURIComponent(orderId)}/buyouts/quote`, {});
  },

  processBuyout(orderId: string): Promise<void> {
    return apiClient.post<void>(`/customers/me/orders/${encodeURIComponent(orderId)}/buyouts`, {});
  },

  getNotifications(options?: ApiClientOptions): Promise<CustomerNotificationApi[]> {
    return apiClient.get<CustomerNotificationApi[]>("/customers/me/notifications", options);
  },

  getNotificationSummaries(
    params: { page?: number; pageSize?: number } = {},
    options?: ApiClientOptions,
  ): Promise<CustomerNotificationListResult> {
    const qs = new URLSearchParams();
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 15));
    return apiClient.get<CustomerNotificationListResult>(
      `/customers/me/notifications/summaries?${qs.toString()}`,
      options,
    );
  },

  getUnreadNotificationCount(options?: ApiClientOptions): Promise<number> {
    return apiClient.get<number>("/customers/me/notifications/unread-count", options);
  },

  getOrderExpirations(withinDays = 7): Promise<ExpiringOrderApi[]> {
    return apiClient.get<ExpiringOrderApi[]>(`/customers/me/orders/expirations?withinDays=${withinDays}`);
  },

  getExpirationSummaries(
    params: { withinDays?: number; page?: number; pageSize?: number } = {},
    options?: ApiClientOptions,
  ): Promise<CustomerExpirationListResult> {
    const qs = new URLSearchParams();
    qs.set("withinDays", String(params.withinDays && params.withinDays > 0 ? params.withinDays : 30));
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<CustomerExpirationListResult>(
      `/customers/me/orders/expirations/summaries?${qs.toString()}`,
      options,
    );
  },

  markNotificationRead(notificationId: string): Promise<CustomerNotificationApi> {
    return apiClient.patch<CustomerNotificationApi>(
      `/customers/me/notifications/${encodeURIComponent(notificationId)}/read`,
      {},
      { quiet: true },
    );
  },

  markAllNotificationsRead(): Promise<CustomerNotificationsMarkAllReadApi> {
    return apiClient.patch<CustomerNotificationsMarkAllReadApi>(
      "/customers/me/notifications/read-all",
      {},
      { quiet: true },
    );
  },

  getIndianStates(): Promise<IndianStateLookupApi[]> {
    return apiClient.get<IndianStateLookupApi[]>("/vendors/locations/states");
  },

  getCitiesByState(stateIso2: string): Promise<IndianCityLookupApi[]> {
    return apiClient.get<IndianCityLookupApi[]>(
      `/vendors/locations/states/${encodeURIComponent(stateIso2)}/cities`,
    );
  },

  getNotificationPreferences(): Promise<CustomerNotificationPreferenceApi> {
    return apiClient.get<CustomerNotificationPreferenceApi>("/customers/me/notification-preferences");
  },

  updateNotificationPreferences(prefs: Omit<CustomerNotificationPreferenceApi, "customerId">): Promise<CustomerNotificationPreferenceApi> {
    return apiClient.put<CustomerNotificationPreferenceApi>("/customers/me/notification-preferences", prefs);
  },

  getFavorites(): Promise<CustomerFavoriteApi[]> {
    return apiClient.get<CustomerFavoriteApi[]>("/customers/me/favorites");
  },

  addFavorite(listingId: string): Promise<CustomerFavoriteApi> {
    return apiClient.post<CustomerFavoriteApi>("/customers/me/favorites", { vendorProductListingId: listingId });
  },

  removeFavorite(listingId: string): Promise<void> {
    return apiClient.delete(`/customers/me/favorites/${encodeURIComponent(listingId)}`);
  },

  getOrderPrescriptions(orderId: string): Promise<CustomerPrescriptionFileApi[]> {
    return apiClient.get<CustomerPrescriptionFileApi[]>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/prescriptions`,
    );
  },

  uploadOrderPrescription(
    orderId: string,
    file: File,
    options?: { acceptedPrescriptionLegal?: boolean; uploadSource?: "checkout" | "order_detail" },
  ): Promise<CustomerPrescriptionFileApi> {
    const data = new FormData();
    data.append("file", file);
    data.append("acceptedPrescriptionLegal", options?.acceptedPrescriptionLegal ? "true" : "false");
    data.append("uploadSource", options?.uploadSource ?? "order_detail");
    data.append("sourceSurface", "customer_web");
    return apiClient.postForm<CustomerPrescriptionFileApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/prescriptions`,
      data,
    );
  },

  deleteOrderPrescription(orderId: string, fileId: string): Promise<void> {
    return apiClient.delete(
      `/customers/me/orders/${encodeURIComponent(orderId)}/prescriptions/${encodeURIComponent(fileId)}`,
    );
  },

  getEquipmentEmergency(orderId: string): Promise<CustomerEquipmentEmergencyStateApi> {
    return apiClient.get<CustomerEquipmentEmergencyStateApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/emergency`,
    );
  },

  raiseEquipmentEmergency(
    orderId: string,
    payload: { reason: string; note?: string },
  ): Promise<EquipmentEmergencyApi> {
    return apiClient.post<EquipmentEmergencyApi>(
      `/customers/me/orders/${encodeURIComponent(orderId)}/emergency`,
      payload,
    );
  },
};

export interface EquipmentEmergencyApi {
  id: string;
  orderId: string;
  orderNumber: string;
  customerName: string;
  customerPhone?: string | null;
  vendorName: string;
  productName: string;
  reason: string;
  reasonLabel: string;
  note?: string | null;
  status: string;
  vendorNotified: boolean;
  createdAt: string;
  acknowledgedAt?: string | null;
  resolvedAt?: string | null;
}

export interface CustomerEquipmentEmergencyStateApi {
  eligible: boolean;
  emergency: EquipmentEmergencyApi | null;
}

export interface CustomerFavoriteApi {
  id: string;
  customerId: string;
  vendorProductListingId: string;
  addedAtUtc: string;
}

export interface CustomerNotificationPreferenceApi {
  customerId: string;
  orderStatusUpdatesEnabled: boolean;
  expirationRemindersEnabled: boolean;
  depositRefundsEnabled: boolean;
  directMessagesEnabled: boolean;
  marketingEmailsEnabled: boolean;
  smsNotificationsEnabled?: boolean;
}

/** @deprecated Use HospitalApi / DoctorApi */
export type HospitalDto = HospitalApi;
export type DoctorDto = DoctorApi;

