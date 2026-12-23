import { apiClient, type ApiClientOptions } from './apiClient';

// Request/Response Types
export interface VendorDto {
  id: string;
  email: string;
  isEmailVerified: boolean;
  verificationTokenExpiryUtc?: string | null;
  accountStatus: string;
  registrationStage: string;
  lastLoginAt?: string;
  createdAt: string;
}

export interface AdminVendorListRow {
  id: string;
  email: string;
  accountStatus: string;
  businessName?: string | null;
  ownerName?: string | null;
  city?: string | null;
  documentCount: number;
  listingCount: number;
  profilePhotoUrl?: string | null;
}

export interface AdminVendorListResult {
  items: AdminVendorListRow[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminVerificationListRow {
  id: string;
  email: string;
  accountStatus: string;
  registrationStage: string;
  isEmailVerified: boolean;
  businessName?: string | null;
  profilePhotoUrl?: string | null;
}

export interface AdminVerificationListResult {
  items: AdminVerificationListRow[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface EquipmentEmergencyDto {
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

export type EquipmentEmergencyStatusFilter = "all" | "open" | "acknowledged" | "resolved" | "live";

export interface EquipmentEmergencyPageDto {
  items: EquipmentEmergencyDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  openCount: number;
  acknowledgedCount: number;
  resolvedCount: number;
}

export interface EquipmentEmergencySettingsDto {
  alertVendorEnabled: boolean;
}

export interface AdminAlertSummaryDto {
  criticalOrderCount: number;
  pendingDepositRefundCount?: number;
  pendingCancellationRefundCount?: number;
  pendingVendorCount: number;
  listingPricingAlertCount: number;
}

export interface AdminAlertFeedCounts {
  all: number;
  orders: number;
  vendors: number;
  listings: number;
  logs: number;
}

export interface AdminAlertFeedItem {
  id: string;
  type: "order" | "vendor" | "listing" | "log";
  title: string;
  description: string;
  status: string;
  timestamp: string;
  link: string;
  orderId?: string | null;
  orderNumber?: string | null;
  listingTitle?: string | null;
  customerName?: string | null;
  vendorName?: string | null;
  amount?: number | null;
  vendorId?: string | null;
  company?: string | null;
  ownerName?: string | null;
  email?: string | null;
  kind?: string | null;
  notes?: string | null;
  actionType?: string | null;
  entityType?: string | null;
  adminId?: string | null;
  adminName?: string | null;
  adminEmail?: string | null;
  oldValue?: string | null;
  newValue?: string | null;
}

export interface AdminAlertFeedResult {
  items: AdminAlertFeedItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  counts: AdminAlertFeedCounts;
}

export interface AdminDashboardPendingVendorRow {
  id: string;
  email: string;
  registrationStage: string;
  isEmailVerified: boolean;
}

export interface AdminDashboardAuditLogRow {
  id: string;
  actionType: string;
  adminName?: string | null;
  adminEmail?: string | null;
  adminId: string;
  entityType: string;
}

export interface AdminDashboardSummaryDto {
  totalVendorCount: number;
  pendingVendorCount: number;
  activeVendorCount: number;
  auditEventCountLast7Days: number;
  dueReturnsCount: number;
  pendingVendors: AdminDashboardPendingVendorRow[];
  recentAuditLogs: AdminDashboardAuditLogRow[];
}

export interface VendorProfileDto {
  id: string;
  vendorId: string;
  businessName: string;
  ownerName: string;
  supportPhone: string;
  gstNumber?: string;
  addressLine1: string;
  addressLine2?: string;
  city: string;
  state: string;
  postalCode: string;
  latitude?: number;
  longitude?: number;
  onboardingCompleted: boolean;
  profilePhotoUrl?: string | null;
}

export interface VendorDocumentDto {
  id: string;
  vendorId: string;
  documentType: string;
  fileUrl: string;
  documentNumber?: string;
  verificationStatus: string;
  rejectionReason?: string;
  verifiedAt?: string;
  originalFileName?: string | null;
}

export interface VendorBankAccountDto {
  id: string;
  vendorId: string;
  accountHolderName: string;
  bankName: string;
  accountNumber: string;
  ifscCode: string;
  verificationStatus: string;
  verifiedAt?: string;
}

export interface VendorServiceAreaDto {
  id: string;
  vendorId: string;
  areaName: string;
  city: string;
  centerLatitude: number;
  centerLongitude: number;
  serviceRadiusKm: number;
  isActive: boolean;
  /** False until Admin sets/confirms coverage radius. */
  isRadiusSetByAdmin?: boolean;
}

export interface VendorWorkingHourDto {
  id: string;
  vendorId: string;
  dayOfWeek: number;
  isOpen: boolean;
  openTime?: string;
  closeTime?: string;
}

export interface VendorProductListingDto {
  id: string;
  vendorId: string;
  productId: string;
  listingTitle: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  availableQuantity: number;
  listingStatus: string;
  favoriteCount: number;
  isChemical?: boolean;
  primaryImageUrl?: string | null;
  primaryThumbnailUrl?: string | null;
}

export interface VendorListingVariantPricingDto {
  variantId: string;
  sku: string;
  sizeValue: number;
  sizeUnit: string;
  isActive: boolean;
  catalogBuyPrice: number;
  catalogVendorPrice: number;
  buyPrice: number;
  vendorPrice: number;
}

export interface VendorListingPricingDto {
  listingId: string;
  vendorId: string;
  vendorName: string;
  productId: string;
  productName: string;
  brandName?: string | null;
  modelName?: string | null;
  categoryName: string;
  isChemical: boolean;
  listingStatus: string;
  availableQuantity: number;
  imageUrl?: string | null;
  isRentEnabled: boolean;
  isBuyEnabled: boolean;
  isCustomPricing: boolean;
  catalogDailyRent: number;
  catalogSecurityDeposit: number;
  catalogBuyPrice?: number | null;
  catalogVendorDailyRent: number;
  catalogVendorBuyPrice?: number | null;
  dailyRent: number;
  securityDeposit: number;
  buyPrice?: number | null;
  vendorDailyRent: number;
  vendorBuyPrice?: number | null;
  variants: VendorListingVariantPricingDto[];
}

export interface SetVendorListingPricingRequest {
  isCustomPricing: boolean;
  dailyRent?: number | null;
  securityDeposit?: number | null;
  buyPrice?: number | null;
  vendorDailyRent?: number | null;
  vendorBuyPrice?: number | null;
  variants: { variantId: string; buyPrice: number; vendorPrice: number }[];
}

export interface AdminUserDto {
  id: string;
  email: string;
  fullName: string;
  role: string;
  isActive: boolean;
  lastLoginAt?: string;
  roleId?: string;
  isSystemUser?: boolean;
  mustChangePassword?: boolean;
}

export interface AdminUserListResult {
  items: AdminUserDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  superAdminCount: number;
}

export interface RegisterAdminUserRequest {
  email: string;
  password: string;
  fullName: string;
  role: string;
  isActive?: boolean;
  roleId?: string;
}

export interface AdminRoleDto {
  id: string;
  code: string;
  name: string;
  description?: string;
  isSystem: boolean;
  isActive: boolean;
  permissionCodes: string[];
}

export interface AdminPermissionDto {
  id: string;
  code: string;
  name: string;
  description?: string;
  category: string;
}

export interface AdminCustomerListItemDto {
  id: string;
  email: string;
  fullName: string;
  phone?: string;
  isEmailVerified: boolean;
  lastLoginAt?: string;
  createdAt: string;
  orderCount: number;
  profilePhotoUrl?: string | null;
}

export interface AdminCustomerListResult {
  items: AdminCustomerListItemDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminCustomerDetailDto {
  id: string;
  email: string;
  fullName: string;
  phone?: string;
  isEmailVerified: boolean;
  lastLoginAt?: string;
  createdAt: string;
  addresses: {
    id: string;
    label?: string;
    line1: string;
    city: string;
    state: string;
    postal: string;
    isDefault: boolean;
  }[];
  recentOrders: {
    id: string;
    orderNumber: string;
    status: string;
    totalAmount: number;
    createdAt: string;
    placedByAdminId?: string;
  }[];
  orderCount: number;
  profilePhotoUrl?: string | null;
}

export interface AdminOrderableListingDto {
  listingId: string;
  vendorId: string;
  productId: string;
  title: string;
  vendorName: string;
  categoryName: string;
  isChemical: boolean;
  isRentEnabled: boolean;
  isBuyEnabled: boolean;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  buyPrice?: number;
  maxBuyPrice?: number;
  availableQuantity: number;
  availabilityStatus: string;
  listingStatus: string;
  primaryImageUrl?: string | null;
  prescriptionRequired?: boolean;
}

export interface VendorImpersonationStartDto {
  exchangeCode: string;
  vendorId: string;
  vendorName: string;
  expiresAt: string;
  targetType?: string;
  targetId?: string;
  targetName?: string;
}

export interface PortalImpersonationStartDto {
  exchangeCode: string;
  targetType: string;
  targetId: string;
  targetName: string;
  expiresAt: string;
}

export interface AdminAuditLogDto {
  id: string;
  adminId: string;
  adminName?: string;
  adminEmail?: string;
  actionType: string;
  entityType: string;
  entityId?: string;
  oldValue?: string;
  newValue?: string;
  notes?: string;
  createdAt: string;
}

export interface AdminAuditLogActorOption {
  id: string;
  label: string;
}

export interface AdminAuditLogListRow {
  id: string;
  actionType: string;
  entityType: string;
  adminId: string;
  adminName?: string | null;
  adminEmail?: string | null;
  oldValue?: string | null;
  newValue?: string | null;
}

export interface AdminAuditLogListResult {
  items: AdminAuditLogListRow[];
  totalCount: number;
  page: number;
  pageSize: number;
  actors: AdminAuditLogActorOption[];
}

export interface AddAdminAuditLogRequest {
  adminUserId: string;
  actionType: string;
  entityType: string;
  entityId?: string;
  oldValue?: string;
  newValue?: string;
  notes?: string;
}

export interface VendorBankAccountDto {
  id: string;
  vendorId: string;
  accountHolderName: string;
  bankName: string;
  accountNumber: string;
  ifscCode: string;
  verificationStatus: string;
  verifiedAt?: string;
}

export interface VerifyVendorBankAccountRequest {
  adminUserId: string;
  vendorId: string;
  bankAccountId: string;
  verificationStatus: string;
  notes?: string;
}

export interface VendorDocumentDto {
  id: string;
  vendorId: string;
  documentType: string;
  fileUrl: string;
  documentNumber?: string;
  verificationStatus: string;
  rejectionReason?: string;
  verifiedAt?: string;
  originalFileName?: string | null;
}

export interface VerifyVendorDocumentRequest {
  adminUserId: string;
  vendorId: string;
  documentId: string;
  verificationStatus: string;
  notes?: string;
}

export interface VendorProductListingDto {
  id: string;
  vendorId: string;
  productId: string;
  listingTitle: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  availableQuantity: number;
  listingStatus: string;
  favoriteCount: number;
  isChemical?: boolean;
  primaryImageUrl?: string | null;
  primaryThumbnailUrl?: string | null;
}

export interface VerifyVendorListingRequest {
  adminUserId: string;
  vendorId: string;
  listingId: string;
  listingStatus: string;
  notes?: string;
}

export interface UpdateVendorServiceAreaRadiusRequest {
  adminUserId: string;
  vendorId: string;
  serviceAreaId: string;
  serviceRadiusKm: number;
  notes?: string;
}

export interface AdminPasswordResetDto {
  vendorId: string;
  message: string;
  updatedAt: string;
}

export interface ForceResetAdminPasswordDto {
  adminUserId: string;
  message: string;
  temporaryPassword: string;
  mustChangePassword: boolean;
  updatedAt: string;
}

export interface ForceResetVendorPasswordRequest {
  adminUserId: string;
  vendorId: string;
  newPassword: string;
  notes?: string;
}

export interface ApproveVendorRequest {
  adminUserId: string;
  vendorId: string;
}

export interface RejectVendorRequest {
  adminUserId: string;
  vendorId: string;
  reason?: string;
}

export interface SuspendVendorRequest {
  adminUserId: string;
  vendorId: string;
  reason?: string;
}

export interface BanVendorRequest {
  adminUserId: string;
  vendorId: string;
  reason?: string;
}

export interface ReactivateVendorRequest {
  adminUserId: string;
  vendorId: string;
  reason?: string;
}

// Catalog DTOs
export interface ProductCategoryDto {
  id: string;
  categoryName: string;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  installationRequired: boolean;
  isChemical?: boolean;
  isActive: boolean;
  emergencySupportEnabled?: boolean;
}

export interface ProductVariantDto {
  id?: string;
  productId?: string;
  sku: string;
  sizeValue: number;
  sizeUnit: string;
  vendorPrice: number;
  buyPrice: number;
  isActive: boolean;
}

export type RentalDiscountType = "none" | "fixed" | "percentage";

export type RentalValueTier = string;

export interface ProductRentalPricingPlanDto {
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
  rentalDurationMasterId?: string | null;
  billingCycles?: number;
  rentalDurationIconId?: string | null;
  iconUrl?: string | null;
  iconThumbnailUrl?: string | null;
  valueTier?: string | null;
  iconName?: string | null;
  discountAmount?: number;
  isAutomatic?: boolean;
  resetToAutomatic?: boolean;
}

export interface RentalDurationMasterDto {
  id: string;
  durationLabel: string;
  durationDays: number;
  sortOrder: number;
  isActive: boolean;
  billingCycles?: number;
}

export interface CreateRentalDurationMasterRequest {
  durationLabel: string;
  durationDays: number;
  billingCycles: number;
  sortOrder: number;
  isActive: boolean;
}

export interface UpdateRentalDurationMasterRequest extends CreateRentalDurationMasterRequest {
  id: string;
}

export interface RentalDurationIconDto {
  id: string;
  name: string;
  valueTier: RentalValueTier | string;
  /** Browser-ready URL (presigned S3 or static). */
  imageUrl: string;
  thumbnailUrl?: string | null;
  sortOrder: number;
  isActive: boolean;
  /** Raw storage key/path to persist on save (same pattern as product images). */
  imageStorageKey?: string | null;
  thumbnailStorageKey?: string | null;
}

export interface CreateRentalDurationIconRequest {
  name: string;
  valueTier: RentalValueTier | string;
  imageUrl: string;
  thumbnailUrl?: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface UpdateRentalDurationIconRequest extends CreateRentalDurationIconRequest {
  id: string;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ProductDto {
  id: string;
  categoryId: string;
  productName: string;
  brandName?: string;
  modelName?: string;
  shortDescription?: string;
  longDescription?: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  buyPrice?: number;
  vendorDailyRent: number;
  vendorWeeklyRent: number;
  vendorMonthlyRent: number;
  vendorSecurityDeposit: number;
  vendorBuyPrice?: number;
  gstPercent: number;
  isRentEnabled: boolean;
  isBuyEnabled: boolean;
  isActive: boolean;
  images?: ProductImageDto[];
  casNumber?: string;
  chemicalFormula?: string;
  purityPercentage?: number;
  molecularWeight?: number;
  baseUnit?: string;
  sdsDocumentUrl?: string;
  coaDocumentUrl?: string;
  favoriteCount: number;
  variants?: ProductVariantDto[];
  rentalPricingPlans?: ProductRentalPricingPlanDto[];
  minimumRentalDays?: number | null;
  /** null/undefined follows the category; true/false overrides it. */
  emergencySupport?: boolean | null;
}

export interface ProductImageDto {
  id: string;
  productId: string;
  imageUrl: string;
  displayOrder: number;
  isPrimary: boolean;
  thumbnailUrl?: string | null;
}

export interface AddProductImageRequest {
  imageUrl: string;
  displayOrder: number;
  isPrimary: boolean;
  thumbnailUrl?: string | null;
}

export interface ProductDocumentDto {
  id: string;
  productId: string;
  documentType: string;
  fileUrl: string;
}

export interface AddProductDocumentRequest {
  documentType: string;
  fileUrl: string;
}

export interface UploadedFileResponse {
  fileUrl: string;
  storageKey?: string | null;
  thumbnailUrl?: string | null;
  thumbnailStorageKey?: string | null;
  fileName?: string;
  originalFileName?: string;
  contentType?: string;
  size?: number;
}

export interface CreateProductCategoryRequest {
  categoryName: string;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  installationRequired: boolean;
  isChemical?: boolean;
  isActive: boolean;
  emergencySupportEnabled?: boolean;
}

export interface UpdateProductCategoryRequest {
  id: string;
  categoryName: string;
  prescriptionRequired: boolean;
  depositRequired: boolean;
  installationRequired: boolean;
  isChemical?: boolean;
  isActive: boolean;
  emergencySupportEnabled?: boolean;
}

export interface AdminDoctorDto {
  id: string;
  fullName: string;
  uniqueCode: string;
  email: string;
  specialization?: string | null;
  contactNumber?: string | null;
  isActive: boolean;
  publicPageUrl?: string | null;
  hospitals?: AdminHospitalDto[] | null;
}

export interface AdminDoctorListResult {
  items: AdminDoctorDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminHospitalDto {
  id: string;
  name: string;
  addressLine1?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  contactNumber?: string | null;
  isActive: boolean;
  doctorIds?: string[] | null;
  doctorNames?: string[] | null;
}

export interface AdminHospitalListResult {
  items: AdminHospitalDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminLookupOptionDto {
  id: string;
  label: string;
  secondary?: string | null;
  badge?: string | null;
}

export interface AdminVendorListingInventoryDto {
  listingId: string;
  totalQuantity: number;
  availableQuantity: number;
  reservedQuantity: number;
  source: "variant" | "flat";
  sizes?: { label: string; sku: string; total: number; available: number }[] | null;
}

export interface AdminHospitalInput {
  name: string;
  addressLine1?: string;
  city?: string;
  state?: string;
  postalCode?: string;
  latitude?: number;
  longitude?: number;
  contactNumber?: string;
}

export interface CreateAdminDoctorRequest {
  fullName: string;
  email: string;
  specialization?: string;
  contactNumber?: string;
  sendEmail?: boolean;
  hospitalIds?: string[];
  newHospitals?: AdminHospitalInput[];
}

export interface UpdateAdminDoctorRequest {
  id: string;
  fullName: string;
  email: string;
  specialization?: string;
  contactNumber?: string;
  isActive: boolean;
  hospitalIds?: string[];
  newHospitals?: AdminHospitalInput[];
}

export interface CreateAdminHospitalRequest extends AdminHospitalInput {
  doctorIds?: string[];
}

export interface UpdateAdminHospitalRequest extends AdminHospitalInput {
  id: string;
  isActive: boolean;
  doctorIds?: string[];
}

export interface CreateProductRequest {
  categoryId: string;
  productName: string;
  brandName?: string;
  modelName?: string;
  shortDescription?: string;
  longDescription?: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  buyPrice?: number;
  vendorDailyRent: number;
  vendorWeeklyRent: number;
  vendorMonthlyRent: number;
  vendorSecurityDeposit: number;
  vendorBuyPrice?: number;
  gstPercent: number;
  isRentEnabled: boolean;
  isBuyEnabled: boolean;
  isActive: boolean;
  casNumber?: string;
  chemicalFormula?: string;
  purityPercentage?: number;
  molecularWeight?: number;
  baseUnit?: string;
  sdsDocumentUrl?: string;
  coaDocumentUrl?: string;
  variants?: ProductVariantDto[];
  rentalPricingPlans?: ProductRentalPricingPlanDto[];
  minimumRentalDays?: number | null;
  /** null/undefined follows the category; true/false overrides it. */
  emergencySupport?: boolean | null;
}

export interface UpdateProductRequest {
  id: string;
  categoryId: string;
  productName: string;
  brandName?: string;
  modelName?: string;
  shortDescription?: string;
  longDescription?: string;
  dailyRent: number;
  weeklyRent: number;
  monthlyRent: number;
  securityDeposit: number;
  buyPrice?: number;
  vendorDailyRent: number;
  vendorWeeklyRent: number;
  vendorMonthlyRent: number;
  vendorSecurityDeposit: number;
  vendorBuyPrice?: number;
  gstPercent: number;
  isRentEnabled: boolean;
  isBuyEnabled: boolean;
  isActive: boolean;
  casNumber?: string;
  chemicalFormula?: string;
  purityPercentage?: number;
  molecularWeight?: number;
  baseUnit?: string;
  sdsDocumentUrl?: string;
  coaDocumentUrl?: string;
  variants?: ProductVariantDto[];
  rentalPricingPlans?: ProductRentalPricingPlanDto[];
  minimumRentalDays?: number | null;
  /** null/undefined follows the category; true/false overrides it. */
  emergencySupport?: boolean | null;
}

export interface ExcelUploadErrorDto {
  row: number;
  sheet: string;
  field: string;
  message: string;
}

export interface ExcelUploadResponseDto {
  success: boolean;
  errors: ExcelUploadErrorDto[];
  categoriesCreated: number;
  productsCreated: number;
}

export interface AdminOrderDetailResult {
  items: AdminOrderDto[];
}

export interface DiscountCodeDto {
  id: string;
  code: string;
  discountType: "percentage" | "fixed" | string;
  discountValue: number;
  maxDiscountAmount?: number | null;
  minimumItemTotal?: number | null;
  startsAt?: string | null;
  endsAt?: string | null;
  isActive: boolean;
  maxTotalUses?: number | null;
  maxUsesPerCustomer?: number | null;
  appliesTo: "rent" | "buy" | "both" | string;
  showToCustomers: boolean;
  usedCount: number;
  productIds: string[];
  categoryIds: string[];
}

export interface SaveDiscountCodeRequest {
  id?: string | null;
  code: string;
  discountType: "percentage" | "fixed";
  discountValue: number;
  maxDiscountAmount?: number | null;
  minimumItemTotal?: number | null;
  startsAt?: string | null;
  endsAt?: string | null;
  isActive: boolean;
  maxTotalUses?: number | null;
  maxUsesPerCustomer?: number | null;
  appliesTo: "rent" | "buy" | "both";
  showToCustomers: boolean;
  productIds: string[];
  categoryIds: string[];
}

export interface AdminOrderDto {
  orderId: string;
  orderNumber: string;
  customerId: string;
  customerName: string;
  customerEmail: string;
  vendorName: string;
  listingTitle: string;
  status: string;
  orderType: string;
  quantity: number;
  rentalDays: number;
  totalAmount: number;
  depositAmount: number;
  vendorSubtotalAmount: number;
  discountCode?: string | null;
  discountAmount?: number;
  gstAmount?: number;
  gstPercent?: number | null;
  vendorPriceSetByAdmin?: boolean;
  createdOnUtc: string;
  startDate?: string | null;
  endDate?: string | null;
  primaryImageUrl?: string | null;
  isExtended?: boolean;
  returnSettlement?: import("@/app/helpers/orderReturn").OrderReturnApi | null;
  cancellationRefund?: import("@/app/helpers/orderCancellation").OrderCancellationApi | null;
  cancelInfo?: import("@/app/helpers/orderCancellation").OrderCancelInfoApi | null;
  productVariantId?: string | null;
  doctorId?: string;
  doctorName?: string;
  doctorSpecialization?: string;
  doctorUniqueCode?: string;
  hospitalId?: string;
  hospitalName?: string;
  hospitalCity?: string;
  doctorContactNumber?: string;
}

export interface AdminOrderListStats {
  totalCount: number;
  revenue: number;
  active: number;
  returned: number;
  failed: number;
}

export interface AdminOrderListResult {
  items: AdminOrderDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  stats: AdminOrderListStats;
  statusCounts: Record<string, number>;
}

export interface AdminExpiringOrderDto {
  orderId: string;
  orderNumber: string;
  customerName: string;
  vendorName: string;
  listingTitle: string;
  status: string;
  orderType: string;
  endDate: string;
  daysLeft: number;
  daysUntilEnd?: number;
  listingPrimaryImageUrl?: string | null;
}

export interface AdminExpirationListResult {
  items: AdminExpiringOrderDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminPendingContinuationDto {
  extensionId: string;
  orderId: string;
  orderNumber: string;
  customerName: string;
  vendorName: string;
  listingTitle: string;
  totalAmount: number;
  createdOnUtc: string;
  type: "extension" | "buyout" | string;
}

export interface AdminPendingContinuationListResult {
  items: AdminPendingContinuationDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface UpdateAdminOrderStatusRequest {
  adminUserId: string;
  orderId: string;
  status: string;
}

export interface AdminReassignVendorOrderRequest {
  adminUserId: string;
  orderId: string;
}

export interface AdminForceCancelRefundOrderRequest {
  adminUserId: string;
  orderId: string;
}

export interface AdminRestartOrderDispatchRequest {
  adminUserId: string;
  orderId: string;
  vendorId?: string | null;
}

export interface AdminEligibleVendorDto {
  vendorId: string;
  listingId: string;
  vendorName: string;
  availableQuantity: number;
  distanceKm: number;
}

export const adminApi = {
  // Vendors
  async getVendors(options?: ApiClientOptions): Promise<VendorDto[]> {
    return apiClient.get<VendorDto[]>('/admin/vendors', options);
  },

  async getVendor(vendorId: string, options?: ApiClientOptions): Promise<VendorDto> {
    return apiClient.get<VendorDto>(`/admin/vendors/${encodeURIComponent(vendorId)}`, options);
  },

  async getVendorSummaries(params: {
    search?: string;
    status?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminVendorListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.status && params.status !== "all") qs.set("status", params.status);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminVendorListResult>(`/admin/vendors/summaries?${qs.toString()}`, options);
  },

  async getVendorVerificationSummaries(params: {
    search?: string;
    status?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminVerificationListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.status && params.status !== "all") qs.set("status", params.status);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminVerificationListResult>(`/admin/vendors/verification-summaries?${qs.toString()}`, options);
  },

  async getVendorProfile(vendorId: string): Promise<VendorProfileDto> {
    return apiClient.get<VendorProfileDto>(`/vendors/${vendorId}/profile`);
  },

  async getVendorDocuments(vendorId: string): Promise<VendorDocumentDto[]> {
    return apiClient.get<VendorDocumentDto[]>(`/vendors/${vendorId}/documents`);
  },

  async getVendorBankAccounts(vendorId: string): Promise<VendorBankAccountDto[]> {
    return apiClient.get<VendorBankAccountDto[]>(`/vendors/${vendorId}/bank-accounts`);
  },

  async getVendorServiceAreas(vendorId: string): Promise<VendorServiceAreaDto[]> {
    return apiClient.get<VendorServiceAreaDto[]>(`/vendors/${vendorId}/service-areas`);
  },

  async updateVendorServiceAreaRadius(
    data: UpdateVendorServiceAreaRadiusRequest
  ): Promise<VendorServiceAreaDto> {
    return apiClient.patch<VendorServiceAreaDto>(
      `/admin/vendors/${data.vendorId}/service-areas/${data.serviceAreaId}/radius`,
      data
    );
  },

  async getVendorWorkingHours(vendorId: string): Promise<VendorWorkingHourDto[]> {
    return apiClient.get<VendorWorkingHourDto[]>(`/vendors/${vendorId}/working-hours`);
  },

  async getVendorProductListings(vendorId: string): Promise<VendorProductListingDto[]> {
    return apiClient.get<VendorProductListingDto[]>(`/vendors/${vendorId}/listings`);
  },

  async getVendorListingPricing(vendorId: string, listingId: string): Promise<VendorListingPricingDto> {
    return apiClient.get<VendorListingPricingDto>(
      `/admin/vendors/${encodeURIComponent(vendorId)}/listings/${encodeURIComponent(listingId)}/pricing`,
    );
  },

  async setVendorListingPricing(
    vendorId: string,
    listingId: string,
    body: SetVendorListingPricingRequest,
  ): Promise<VendorListingPricingDto> {
    return apiClient.put<VendorListingPricingDto>(
      `/admin/vendors/${encodeURIComponent(vendorId)}/listings/${encodeURIComponent(listingId)}/pricing`,
      body,
    );
  },

  async getVendorInventorySummaries(vendorId: string): Promise<AdminVendorListingInventoryDto[]> {
    return apiClient.get<AdminVendorListingInventoryDto[]>(
      `/admin/vendors/${encodeURIComponent(vendorId)}/inventory-summaries`,
    );
  },

  // Admin Users
  async getAdminUsers(): Promise<AdminUserDto[]> {
    return apiClient.get<AdminUserDto[]>('/admin/users');
  },

  async getAdminUserSummaries(params: {
    search?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminUserListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminUserListResult>(`/admin/users/summaries?${qs.toString()}`, options);
  },

  async registerAdminUser(data: RegisterAdminUserRequest): Promise<AdminUserDto> {
    return apiClient.post<AdminUserDto>('/admin/users', data);
  },

  async getOwnAdminProfile(): Promise<AdminUserDto> {
    return apiClient.get<AdminUserDto>('/admin/me');
  },

  async updateAdminUser(adminId: string, data: {
    fullName?: string;
    email?: string;
    role?: string;
    roleId?: string;
    isActive?: boolean;
  }): Promise<AdminUserDto> {
    return apiClient.patch<AdminUserDto>(`/admin/users/${adminId}`, data);
  },

  async updateOwnAdminProfile(data: {
    fullName?: string;
    email?: string;
    currentPassword?: string;
    newPassword?: string;
  }): Promise<AdminUserDto> {
    return apiClient.patch<AdminUserDto>('/admin/me', data);
  },

  async forceResetAdminPassword(
    adminId: string,
    data?: { newPassword?: string; notes?: string },
  ): Promise<ForceResetAdminPasswordDto> {
    return apiClient.patch<ForceResetAdminPasswordDto>(
      `/admin/users/${adminId}/password/reset`,
      data ?? {},
    );
  },

  // Audit Logs
  async getAuditLogs(adminUserId?: string, options?: ApiClientOptions): Promise<AdminAuditLogDto[]> {
    const url = adminUserId ? `/admin/audit-logs?adminUserId=${adminUserId}` : '/admin/audit-logs';
    return apiClient.get<AdminAuditLogDto[]>(url, options);
  },

  async getAdminAuditLogSummaries(params: {
    search?: string;
    adminUserId?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminAuditLogListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.adminUserId && params.adminUserId !== "all") qs.set("adminUserId", params.adminUserId);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminAuditLogListResult>(`/admin/audit-logs/summaries?${qs.toString()}`, options);
  },

  async addAuditLog(data: AddAdminAuditLogRequest): Promise<AdminAuditLogDto> {
    return apiClient.post<AdminAuditLogDto>('/admin/audit-logs', data);
  },

  // Vendor Verification
  async verifyVendorBankAccount(data: VerifyVendorBankAccountRequest): Promise<VendorBankAccountDto> {
    return apiClient.patch<VendorBankAccountDto>(
      `/admin/vendors/${data.vendorId}/bank-accounts/${data.bankAccountId}/verification`,
      data
    );
  },

  async verifyVendorDocument(data: VerifyVendorDocumentRequest): Promise<VendorDocumentDto> {
    return apiClient.patch<VendorDocumentDto>(
      `/admin/vendors/${data.vendorId}/documents/${data.documentId}/verification`,
      data
    );
  },

  async autoVerifyVendorDocument(vendorId: string, documentId: string): Promise<VendorDocumentDto> {
    return apiClient.post<VendorDocumentDto>(
      `/vendors/${vendorId}/documents/${documentId}/verify`,
      {}
    );
  },

  async autoVerifyVendorBankAccount(vendorId: string, bankAccountId: string): Promise<VendorBankAccountDto> {
    return apiClient.post<VendorBankAccountDto>(
      `/vendors/${vendorId}/bank-accounts/${bankAccountId}/verify`,
      {}
    );
  },

  async verifyVendorListing(data: VerifyVendorListingRequest): Promise<VendorProductListingDto> {
    return apiClient.patch<VendorProductListingDto>(
      `/admin/vendors/${data.vendorId}/listings/${data.listingId}/verification`,
      data
    );
  },

  // Vendor Password Reset
  async forceResetVendorPassword(data: ForceResetVendorPasswordRequest): Promise<AdminPasswordResetDto> {
    return apiClient.patch<AdminPasswordResetDto>(
      `/admin/vendors/${data.vendorId}/password/reset`,
      data
    );
  },

  async approveVendor(data: ApproveVendorRequest): Promise<VendorDto> {
    return apiClient.patch<VendorDto>(`/admin/vendors/${data.vendorId}/approve`, data);
  },

  async rejectVendor(data: RejectVendorRequest): Promise<VendorDto> {
    return apiClient.patch<VendorDto>(`/admin/vendors/${data.vendorId}/reject`, data);
  },

  async suspendVendor(data: SuspendVendorRequest): Promise<VendorDto> {
    return apiClient.patch<VendorDto>(`/admin/vendors/${data.vendorId}/suspend`, data);
  },

  async banVendor(data: BanVendorRequest): Promise<VendorDto> {
    return apiClient.patch<VendorDto>(`/admin/vendors/${data.vendorId}/ban`, data);
  },

  async reactivateVendor(data: ReactivateVendorRequest): Promise<VendorDto> {
    return apiClient.patch<VendorDto>(`/admin/vendors/${data.vendorId}/reactivate`, data);
  },

  // Catalog Management
  async getProductCategories(): Promise<ProductCategoryDto[]> {
    return apiClient.get<ProductCategoryDto[]>('/admin/catalog/categories');
  },

  async createProductCategory(data: CreateProductCategoryRequest): Promise<ProductCategoryDto> {
    return apiClient.post<ProductCategoryDto>('/admin/catalog/categories', data);
  },

  async updateProductCategory(id: string, data: UpdateProductCategoryRequest): Promise<ProductCategoryDto> {
    return apiClient.put<ProductCategoryDto>(`/admin/catalog/categories/${id}`, data);
  },

  async deleteProductCategory(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/categories/${id}`);
  },

  async getRentalDurationMasters(activeOnly = false): Promise<RentalDurationMasterDto[]> {
    const qs = activeOnly ? "?activeOnly=true" : "";
    return apiClient.get<RentalDurationMasterDto[]>(`/admin/catalog/rental-durations${qs}`);
  },

  async createRentalDurationMaster(data: CreateRentalDurationMasterRequest): Promise<RentalDurationMasterDto> {
    return apiClient.post<RentalDurationMasterDto>("/admin/catalog/rental-durations", data);
  },

  async updateRentalDurationMaster(id: string, data: UpdateRentalDurationMasterRequest): Promise<RentalDurationMasterDto> {
    return apiClient.put<RentalDurationMasterDto>(`/admin/catalog/rental-durations/${id}`, data);
  },

  async deleteRentalDurationMaster(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/rental-durations/${id}`);
  },

  async getRentalDurationIcons(activeOnly = false): Promise<RentalDurationIconDto[]> {
    const qs = activeOnly ? "?activeOnly=true" : "";
    return apiClient.get<RentalDurationIconDto[]>(`/admin/catalog/rental-duration-icons${qs}`);
  },

  async createRentalDurationIcon(data: CreateRentalDurationIconRequest): Promise<RentalDurationIconDto> {
    return apiClient.post<RentalDurationIconDto>("/admin/catalog/rental-duration-icons", data);
  },

  async updateRentalDurationIcon(id: string, data: UpdateRentalDurationIconRequest): Promise<RentalDurationIconDto> {
    return apiClient.put<RentalDurationIconDto>(`/admin/catalog/rental-duration-icons/${id}`, data);
  },

  async deleteRentalDurationIcon(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/rental-duration-icons/${id}`);
  },

  async uploadRentalIconFile(file: File): Promise<UploadedFileResponse> {
    const data = new FormData();
    data.append("vendorId", "common");
    data.append("file", file);
    data.append("folderType", "RentalIcons");
    return apiClient.postForm<UploadedFileResponse>("/files/upload", data);
  },

  async getProducts(categoryId?: string): Promise<ProductDto[]> {
    const url = categoryId ? `/admin/catalog/products?categoryId=${categoryId}` : '/admin/catalog/products';
    return apiClient.get<ProductDto[]>(url);
  },

  async getProductSummaries(params: {
    search?: string;
    categoryId?: string;
    status?: "all" | "active" | "inactive";
    favoritesOnly?: boolean;
    isChemical?: boolean;
    ids?: string[];
    page?: number;
    pageSize?: number;
  } = {}): Promise<PagedResult<ProductDto>> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.categoryId) qs.set("categoryId", params.categoryId);
    if (params.status && params.status !== "all") qs.set("status", params.status);
    if (params.favoritesOnly) qs.set("favoritesOnly", "true");
    if (typeof params.isChemical === "boolean") qs.set("isChemical", String(params.isChemical));
    const ids = params.ids?.map((id) => id.trim()).filter(Boolean) ?? [];
    if (ids.length > 0) qs.set("ids", ids.join(","));
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 10));
    return apiClient.get<PagedResult<ProductDto>>(`/admin/catalog/product-summaries?${qs.toString()}`);
  },

  async getProduct(id: string): Promise<ProductDto> {
    return apiClient.get<ProductDto>(`/admin/catalog/products/${id}`);
  },

  async getAllProductSummaries(params: {
    search?: string;
    categoryId?: string;
    status?: "all" | "active" | "inactive";
    favoritesOnly?: boolean;
    isChemical?: boolean;
    ids?: string[];
  } = {}): Promise<ProductDto[]> {
    const pageSize = 100;
    const first = await this.getProductSummaries({ ...params, page: 1, pageSize });
    const items = [...first.items];
    const totalPages = Math.max(1, Math.ceil(first.totalCount / pageSize));
    for (let page = 2; page <= totalPages; page++) {
      const next = await this.getProductSummaries({ ...params, page, pageSize });
      items.push(...next.items);
    }
    return items;
  },

  async previewRentalPricing(data: {
    dailyRent: number;
    buyPrice?: number | null;
    isRentEnabled: boolean;
    minimumRentalDays?: number | null;
    existingPlans?: ProductRentalPricingPlanDto[];
  }): Promise<{
    plans: ProductRentalPricingPlanDto[];
    economicMaximumDays?: number | null;
    eligiblePlanCount: number;
    configuredDurationCount: number;
    mostPopularDurationLabel?: string | null;
  }> {
    return apiClient.post("/admin/catalog/rental-pricing/preview", {
      dailyRent: data.dailyRent,
      buyPrice: data.buyPrice,
      isRentEnabled: data.isRentEnabled,
      minimumRentalDays: data.minimumRentalDays ?? null,
      existingPlans: data.existingPlans,
    });
  },

  async recalculateProductRentalPricing(productId: string, resetManualOverrides = false): Promise<ProductDto> {
    return apiClient.post(`/admin/catalog/products/${productId}/rental-pricing/recalculate`, {
      resetManualOverrides,
    });
  },

  async recalculateAllRentalPricing(resetManualOverrides = false): Promise<{ productsProcessed: number }> {
    return apiClient.post("/admin/catalog/rental-pricing/recalculate", {
      resetManualOverrides,
    });
  },

  async createProduct(data: CreateProductRequest): Promise<ProductDto> {
    return apiClient.post<ProductDto>('/admin/catalog/products', data);
  },

  async updateProduct(id: string, data: UpdateProductRequest): Promise<ProductDto> {
    return apiClient.put<ProductDto>(`/admin/catalog/products/${id}`, data);
  },

  async deleteProduct(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/products/${id}`);
  },

  async uploadProductImageFile(file: File): Promise<UploadedFileResponse> {
    const data = new FormData();
    data.append("vendorId", "common");
    data.append("file", file);
    data.append("folderType", "ProductImages");
    return apiClient.postForm<UploadedFileResponse>("/files/upload", data);
  },

  async getProductImages(productId: string): Promise<ProductImageDto[]> {
    return apiClient.get<ProductImageDto[]>(`/admin/catalog/products/${productId}/images`);
  },

  async addProductImage(productId: string, data: AddProductImageRequest): Promise<ProductImageDto> {
    return apiClient.post<ProductImageDto>(`/admin/catalog/products/${productId}/images`, {
      productId,
      ...data,
    });
  },

  async deleteProductImage(productId: string, imageId: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/products/${productId}/images/${imageId}`);
  },

  async setPrimaryProductImage(productId: string, imageId: string): Promise<void> {
    return apiClient.patch<void>(`/admin/catalog/products/${productId}/images/${imageId}/primary`, {
      productId,
      imageId,
    });
  },

  async uploadProductDocumentFile(file: File): Promise<UploadedFileResponse> {
    const data = new FormData();
    data.append("vendorId", "common");
    data.append("file", file);
    data.append("folderType", "ProductDocuments");
    return apiClient.postForm<UploadedFileResponse>("/files/upload", data);
  },

  async getProductDocuments(productId: string): Promise<ProductDocumentDto[]> {
    return apiClient.get<ProductDocumentDto[]>(`/admin/catalog/products/${productId}/documents`);
  },

  async addProductDocument(productId: string, data: AddProductDocumentRequest): Promise<ProductDocumentDto> {
    return apiClient.post<ProductDocumentDto>(`/admin/catalog/products/${productId}/documents`, {
      productId,
      ...data,
    });
  },

  async deleteProductDocument(productId: string, documentId: string): Promise<void> {
    return apiClient.delete<void>(`/admin/catalog/products/${productId}/documents/${documentId}`);
  },

  async uploadCatalogExcel(file: File, isChemical: boolean = false): Promise<ExcelUploadResponseDto> {
    const formData = new FormData();
    formData.append('file', file);
    return apiClient.postForm<ExcelUploadResponseDto>(`/admin/catalog/upload-excel?isChemical=${isChemical}`, formData);
  },

  async downloadCatalogExcel(isChemical: boolean = false): Promise<void> {
    const filename = `catalog_${isChemical ? 'chemical' : 'equipment'}_export_${new Date().toISOString().slice(0, 19).replace(/[:T]/g, "_")}.xlsx`;
    return apiClient.downloadBlob(`/admin/catalog/download-excel?isChemical=${isChemical}`, filename);
  },

  /** Emergencies still waiting for acknowledge. Used by the popup, alarm and bell count. */
  async getEquipmentEmergencies(options?: ApiClientOptions): Promise<EquipmentEmergencyDto[]> {
    return apiClient.get<EquipmentEmergencyDto[]>("/admin/emergencies?status=open", options);
  },

  async getEquipmentEmergencyPage(
    params: { status?: EquipmentEmergencyStatusFilter; page: number; pageSize: number },
    options?: ApiClientOptions,
  ): Promise<EquipmentEmergencyPageDto> {
    const query = new URLSearchParams({
      status: params.status ?? "all",
      page: String(params.page),
      pageSize: String(params.pageSize),
    });
    return apiClient.get<EquipmentEmergencyPageDto>(`/admin/emergencies/page?${query.toString()}`, options);
  },

  async getOrderEquipmentEmergencies(orderId: string, options?: ApiClientOptions): Promise<EquipmentEmergencyDto[]> {
    return apiClient.get<EquipmentEmergencyDto[]>(
      `/admin/emergencies?orderId=${encodeURIComponent(orderId)}`,
      options,
    );
  },

  async acknowledgeEquipmentEmergency(id: string): Promise<EquipmentEmergencyDto> {
    return apiClient.post<EquipmentEmergencyDto>(`/admin/emergencies/${encodeURIComponent(id)}/acknowledge`, {});
  },

  async resolveEquipmentEmergency(id: string): Promise<EquipmentEmergencyDto> {
    return apiClient.post<EquipmentEmergencyDto>(`/admin/emergencies/${encodeURIComponent(id)}/resolve`, {});
  },

  async getEquipmentEmergencySettings(): Promise<EquipmentEmergencySettingsDto> {
    return apiClient.get<EquipmentEmergencySettingsDto>("/admin/emergency-settings");
  },

  async updateEquipmentEmergencySettings(alertVendorEnabled: boolean): Promise<EquipmentEmergencySettingsDto> {
    return apiClient.put<EquipmentEmergencySettingsDto>("/admin/emergency-settings", { alertVendorEnabled });
  },

  async getAdminAlertSummary(options?: ApiClientOptions): Promise<AdminAlertSummaryDto> {
    return apiClient.get<AdminAlertSummaryDto>('/admin/alerts/summary', options);
  },

  async getAdminAlertFeed(params: {
    tab?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminAlertFeedResult> {
    const qs = new URLSearchParams();
    if (params.tab) qs.set("tab", params.tab);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 15));
    return apiClient.get<AdminAlertFeedResult>(`/admin/alerts/feed?${qs.toString()}`, options);
  },

  async getAdminDashboardSummary(options?: ApiClientOptions): Promise<AdminDashboardSummaryDto> {
    return apiClient.get<AdminDashboardSummaryDto>('/admin/dashboard/summary', options);
  },

  async getAdminOrders(options?: ApiClientOptions): Promise<AdminOrderDto[]> {
    return apiClient.get<AdminOrderDto[]>('/admin/orders', options);
  },

  async getAdminOrderDetail(orderId: string, options?: ApiClientOptions): Promise<AdminOrderDetailResult> {
    return apiClient.get<AdminOrderDetailResult>(`/admin/orders/${encodeURIComponent(orderId)}`, options);
  },

  async getAdminOrderSummaries(params: {
    search?: string;
    status?: string;
    /** Inclusive UTC instant. The orders page sends the start of the selected minute. */
    from?: string;
    /** Inclusive UTC instant. The API includes the whole selected minute. */
    to?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminOrderListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (params.status && params.status !== "all") qs.set("status", params.status);
    if (params.from) qs.set("from", params.from);
    if (params.to) qs.set("to", params.to);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminOrderListResult>(`/admin/orders/summaries?${qs.toString()}`, options);
  },

  async getAdminOrderPrescriptions(orderId: string) {
    return apiClient.get<import("./customerApi").CustomerPrescriptionFileApi[]>(
      `/admin/orders/${encodeURIComponent(orderId)}/prescriptions`,
    );
  },

  async getAdminOrderExpirations(withinDays = 7): Promise<AdminExpiringOrderDto[]> {
    return apiClient.get<AdminExpiringOrderDto[]>(`/admin/orders/expirations?withinDays=${withinDays}`);
  },

  async getAdminExpirationSummaries(params: {
    withinDays?: number;
    search?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminExpirationListResult> {
    const qs = new URLSearchParams();
    qs.set("withinDays", String(params.withinDays && params.withinDays > 0 ? params.withinDays : 7));
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminExpirationListResult>(`/admin/orders/expirations/summaries?${qs.toString()}`, options);
  },

  async updateAdminOrderStatus(data: UpdateAdminOrderStatusRequest): Promise<AdminOrderDto> {
    return apiClient.patch<AdminOrderDto>(`/admin/orders/${data.orderId}/status`, data);
  },

  async reassignVendorOrder(data: AdminReassignVendorOrderRequest): Promise<AdminOrderDto> {
    return apiClient.post<AdminOrderDto>(`/admin/orders/${data.orderId}/reassign`, data);
  },

  async forceCancelRefundOrder(data: AdminForceCancelRefundOrderRequest): Promise<AdminOrderDto> {
    return apiClient.post<AdminOrderDto>(`/admin/orders/${data.orderId}/cancel-refund`, data);
  },

  async refundOrderCancellation(
    orderId: string,
    chargeAmount: number,
    chargeReason?: string,
    manualReference?: string,
  ): Promise<import("@/app/helpers/orderCancellation").OrderCancellationApi> {
    return apiClient.post(`/admin/orders/${orderId}/cancellation-refund`, {
      orderId,
      chargeAmount,
      chargeReason: chargeReason?.trim() || null,
      manualReference: manualReference?.trim() || null,
    });
  },

  async refundOrderDeposit(orderId: string, manualReference?: string): Promise<import("@/app/helpers/orderReturn").OrderReturnApi> {
    return apiClient.post(`/admin/orders/${orderId}/deposit-refund`, {
      orderId,
      manualReference: manualReference?.trim() || null,
    });
  },

  async restartOrderDispatch(data: AdminRestartOrderDispatchRequest): Promise<AdminOrderDto> {
    return apiClient.post<AdminOrderDto>(`/admin/orders/${data.orderId}/restart-dispatch`, data);
  },

  async getOrderEligibleVendors(orderId: string): Promise<AdminEligibleVendorDto[]> {
    return apiClient.get<AdminEligibleVendorDto[]>(`/admin/orders/${orderId}/eligible-vendors`);
  },

  async getListingEligibleVendors(params: {
    listingId: string;
    customerId: string;
    customerAddressId?: string;
    quantity: number;
    productVariantId?: string;
    deliveryOption: string;
  }): Promise<AdminEligibleVendorDto[]> {
    const query = new URLSearchParams();
    query.set("customerId", params.customerId);
    if (params.customerAddressId) query.set("customerAddressId", params.customerAddressId);
    query.set("quantity", String(params.quantity));
    if (params.productVariantId) query.set("productVariantId", params.productVariantId);
    query.set("deliveryOption", params.deliveryOption);
    return apiClient.get<AdminEligibleVendorDto[]>(
      `/admin/listings/${params.listingId}/eligible-vendors?${query.toString()}`,
    );
  },

  async getAdminOrderContinuations(orderId: string): Promise<import('./vendorOnboardingApi').OrderContinuationsDto> {
    return apiClient.get<import('./vendorOnboardingApi').OrderContinuationsDto>(`/admin/orders/${orderId}/continuations`);
  },

  async getAdminAllPendingContinuations(): Promise<any[]> {
    return apiClient.get<any[]>(`/admin/orders/continuations/pending`);
  },

  async getAdminPendingContinuationSummaries(params: {
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminPendingContinuationListResult> {
    const qs = new URLSearchParams();
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminPendingContinuationListResult>(
      `/admin/orders/continuations/pending/summaries?${qs.toString()}`,
      options,
    );
  },

  async approveAdminExtension(orderId: string, extensionId: string, adminUserId: string, overrides?: any): Promise<void> {
    const payload = { adminUserId, ...overrides };
    return apiClient.post(`/admin/orders/${orderId}/extensions/${extensionId}/approve`, payload);
  },

  async cancelAdminExtension(orderId: string, extensionId: string, adminUserId: string): Promise<void> {
    return apiClient.post(`/admin/orders/${orderId}/extensions/${extensionId}/cancel`, { adminUserId });
  },

  async approveAdminBuyout(orderId: string, buyoutId: string, adminUserId: string, overrides?: any): Promise<void> {
    const payload = { adminUserId, ...overrides };
    return apiClient.post(`/admin/orders/${orderId}/buyouts/${buyoutId}/approve`, payload);
  },

  async cancelAdminBuyout(orderId: string, buyoutId: string, adminUserId: string): Promise<void> {
    return apiClient.post(`/admin/orders/${orderId}/buyouts/${buyoutId}/cancel`, { adminUserId });
  },

  async getAdminRoles(): Promise<AdminRoleDto[]> {
    return apiClient.get<AdminRoleDto[]>("/admin/roles");
  },

  async getAdminPermissions(): Promise<AdminPermissionDto[]> {
    return apiClient.get<AdminPermissionDto[]>("/admin/permissions");
  },

  async createAdminRole(data: { code: string; name: string; description?: string; permissionCodes: string[] }): Promise<AdminRoleDto> {
    return apiClient.post<AdminRoleDto>("/admin/roles", data);
  },

  async updateAdminRole(roleId: string, data: { name: string; description?: string; isActive: boolean; permissionCodes: string[] }): Promise<AdminRoleDto> {
    return apiClient.put<AdminRoleDto>(`/admin/roles/${roleId}`, data);
  },

  async getAdminCustomers(search?: string): Promise<AdminCustomerListItemDto[]> {
    const q = search ? `?search=${encodeURIComponent(search)}` : "";
    return apiClient.get<AdminCustomerListItemDto[]>(`/admin/customers${q}`);
  },

  async getAdminCustomerSummaries(params: {
    search?: string;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminCustomerListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminCustomerListResult>(`/admin/customers/summaries?${qs.toString()}`, options);
  },

  async getAdminCustomer(
    customerId: string,
    ordersPage = 1,
    ordersPageSize = 10,
  ): Promise<AdminCustomerDetailDto> {
    const params = new URLSearchParams({
      ordersPage: String(ordersPage),
      ordersPageSize: String(ordersPageSize),
    });
    return apiClient.get<AdminCustomerDetailDto>(`/admin/customers/${customerId}?${params.toString()}`);
  },

  async searchOrderableListings(search?: string, take = 40, isChemical?: boolean): Promise<AdminOrderableListingDto[]> {
    const params = new URLSearchParams();
    if (search?.trim()) params.set("search", search.trim());
    params.set("take", String(take));
    if (typeof isChemical === "boolean") params.set("isChemical", String(isChemical));
    return apiClient.get<AdminOrderableListingDto[]>(`/admin/orderable-listings?${params.toString()}`);
  },

  async placeOrderForCustomer(customerId: string, data: {
    customerAddressId?: string;
    deliveryOption: string;
    discountCode?: string;
    lines: {
      listingId: string;
      quantity: number;
      rentalDays: number;
      rentalPeriodUnit?: "day" | "week" | "month";
      orderType: string;
      rentalPricingPlanId?: string;
      productVariantId?: string;
      doctorId?: string;
      hospitalId?: string;
      contactNumber?: string;
      referenceNumber?: string;
      preferredVendorId?: string;
    }[];
  }): Promise<{
    checkoutSessionId: string;
    razorpayKeyId: string;
    razorpayOrderId?: string | null;
    amount: number;
    currency: string;
    paymentLinkUrl?: string | null;
    orders: { id: string; orderNumber: string; listingId?: string; listingTitle?: string; listingPrimaryImageUrl?: string | null }[];
    failedLines: { listingId: string; reasonCode: string; message: string }[];
    /** @deprecated use orders — kept for older UI paths */
    placedOrders?: { id: string; orderNumber: string; listingId?: string; listingTitle?: string; listingPrimaryImageUrl?: string | null }[];
  }> {
    const result = await apiClient.post<{
      checkoutSessionId: string;
      razorpayKeyId: string;
      razorpayOrderId?: string | null;
      amount: number;
      currency: string;
      paymentLinkUrl?: string | null;
      orders: { id: string; orderNumber: string; listingId?: string; listingTitle?: string; listingPrimaryImageUrl?: string | null }[];
      failedLines: { listingId: string; reasonCode: string; message: string }[];
    }>(`/admin/customers/${customerId}/orders`, data);
    return {
      ...result,
      placedOrders: result.orders,
    };
  },

  async impersonateVendor(vendorId: string): Promise<VendorImpersonationStartDto> {
    return apiClient.post<VendorImpersonationStartDto>(`/admin/vendors/${vendorId}/impersonate`, { vendorId });
  },

  async impersonateCustomer(customerId: string): Promise<PortalImpersonationStartDto> {
    return apiClient.post<PortalImpersonationStartDto>(`/admin/customers/${customerId}/impersonate`, { customerId });
  },

  // Doctors (Admin-owned medical directory)
  async getDoctors(search?: string, isActive?: boolean): Promise<AdminDoctorDto[]> {
    const qs = new URLSearchParams();
    if (search?.trim()) qs.set("search", search.trim());
    if (typeof isActive === "boolean") qs.set("isActive", String(isActive));
    const q = qs.toString();
    return apiClient.get<AdminDoctorDto[]>(`/admin/doctors${q ? `?${q}` : ""}`);
  },

  async getDoctorSummaries(params: {
    search?: string;
    isActive?: boolean;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminDoctorListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (typeof params.isActive === "boolean") qs.set("isActive", String(params.isActive));
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminDoctorListResult>(`/admin/doctors/summaries?${qs.toString()}`, options);
  },

  async getDoctorOptions(params: {
    search?: string;
    isActive?: boolean;
  } = {}, options?: ApiClientOptions): Promise<AdminLookupOptionDto[]> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (typeof params.isActive === "boolean") qs.set("isActive", String(params.isActive));
    const q = qs.toString();
    return apiClient.get<AdminLookupOptionDto[]>(`/admin/doctors/options${q ? `?${q}` : ""}`, options);
  },

  async getDoctor(id: string): Promise<AdminDoctorDto> {
    return apiClient.get<AdminDoctorDto>(`/admin/doctors/${id}`);
  },

  async createDoctor(data: CreateAdminDoctorRequest): Promise<AdminDoctorDto> {
    return apiClient.post<AdminDoctorDto>("/admin/doctors", data);
  },

  async updateDoctor(id: string, data: UpdateAdminDoctorRequest): Promise<AdminDoctorDto> {
    return apiClient.put<AdminDoctorDto>(`/admin/doctors/${id}`, { ...data, id });
  },

  async deleteDoctor(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/doctors/${id}`);
  },

  async resendDoctorEmail(id: string): Promise<void> {
    return apiClient.post<void>(`/admin/doctors/${id}/resend-email`, {});
  },

  async downloadDoctorQr(id: string, uniqueCode: string): Promise<void> {
    return apiClient.downloadBlob(`/admin/doctors/${id}/qr.png`, `doctor-${uniqueCode}-qr.png`);
  },

  async downloadDoctorQrCard(id: string, uniqueCode: string): Promise<void> {
    return apiClient.downloadBlob(`/admin/doctors/${id}/qr-card.png`, `doctor-${uniqueCode}-card.png`);
  },

  async getDoctorQrObjectUrl(id: string): Promise<string> {
    const blob = await apiClient.fetchBlob(`/admin/doctors/${id}/qr.png`);
    return URL.createObjectURL(blob);
  },

  async getHospitals(search?: string, isActive?: boolean): Promise<AdminHospitalDto[]> {
    const qs = new URLSearchParams();
    if (search?.trim()) qs.set("search", search.trim());
    if (typeof isActive === "boolean") qs.set("isActive", String(isActive));
    const q = qs.toString();
    return apiClient.get<AdminHospitalDto[]>(`/admin/hospitals${q ? `?${q}` : ""}`);
  },

  async getHospitalSummaries(params: {
    search?: string;
    isActive?: boolean;
    page?: number;
    pageSize?: number;
  } = {}, options?: ApiClientOptions): Promise<AdminHospitalListResult> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (typeof params.isActive === "boolean") qs.set("isActive", String(params.isActive));
    qs.set("page", String(params.page && params.page > 0 ? params.page : 1));
    qs.set("pageSize", String(params.pageSize && params.pageSize > 0 ? params.pageSize : 8));
    return apiClient.get<AdminHospitalListResult>(`/admin/hospitals/summaries?${qs.toString()}`, options);
  },

  async getHospitalOptions(params: {
    search?: string;
    isActive?: boolean;
  } = {}, options?: ApiClientOptions): Promise<AdminLookupOptionDto[]> {
    const qs = new URLSearchParams();
    const search = params.search?.trim();
    if (search) qs.set("search", search);
    if (typeof params.isActive === "boolean") qs.set("isActive", String(params.isActive));
    const q = qs.toString();
    return apiClient.get<AdminLookupOptionDto[]>(`/admin/hospitals/options${q ? `?${q}` : ""}`, options);
  },

  async createHospital(data: CreateAdminHospitalRequest): Promise<AdminHospitalDto> {
    return apiClient.post<AdminHospitalDto>("/admin/hospitals", data);
  },

  async updateHospital(id: string, data: UpdateAdminHospitalRequest): Promise<AdminHospitalDto> {
    return apiClient.put<AdminHospitalDto>(`/admin/hospitals/${id}`, { ...data, id });
  },

  async deleteHospital(id: string): Promise<void> {
    return apiClient.delete<void>(`/admin/hospitals/${id}`);
  },

  async getPlatformSmsSettings(): Promise<PlatformSmsSettingsDto> {
    return apiClient.get<PlatformSmsSettingsDto>("/admin/sms-settings");
  },

  async updatePlatformSmsSettings(
    data: Omit<PlatformSmsSettingsDto, "smsConfigured">,
  ): Promise<PlatformSmsSettingsDto> {
    return apiClient.put<PlatformSmsSettingsDto>("/admin/sms-settings", data);
  },

  async getDiscountCodes(): Promise<DiscountCodeDto[]> {
    return apiClient.get<DiscountCodeDto[]>("/admin/catalog/discount-codes");
  },

  async saveDiscountCode(data: SaveDiscountCodeRequest): Promise<DiscountCodeDto> {
    return apiClient.post<DiscountCodeDto>("/admin/catalog/discount-codes", data);
  },
};

export interface PlatformSmsSettingsDto {
  transactionalSmsEnabled: boolean;
  customerOrderPlaced: boolean;
  customerOrderConfirmed: boolean;
  customerOrderCancelled: boolean;
  customerOrderStatusUpdated: boolean;
  customerOrderDispatchFailed: boolean;
  customerOrderExpiring: boolean;
  vendorNewOrder: boolean;
  vendorAccountApproved: boolean;
  vendorAccountRejected: boolean;
  vendorAccountSuspended: boolean;
  vendorAccountBanned: boolean;
  vendorAccountReactivated: boolean;
  vendorBankVerified: boolean;
  vendorDocumentVerified: boolean;
  vendorServiceAreaUpdated: boolean;
  phoneOtpEnabled: boolean;
  smsConfigured: boolean;
}
