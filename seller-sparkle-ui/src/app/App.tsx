import { useEffect } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { BrowserRouter, Route, Routes, Navigate, useLocation, useParams } from "react-router-dom";
import { Toaster as Sonner } from "@/app/components/ui/sonner";
import { Toaster } from "@/app/components/ui/toaster";
import { TooltipProvider } from "@/app/components/ui/tooltip";
import { AuthProvider } from "@/app/guards/AuthContext";
import { CartProvider } from "@/app/contexts/CartContext";
import { AppShell } from "@/app/components/layout/AppShell";
import { OfflineBanner } from "@/app/components/shared/OfflineBanner";
import { BootSplashDismiss } from "@/app/helpers/bootSplash";
import { StandalonePortalLoader } from "@/app/components/shared/PortalGlobalLoader";

import Index from "@/app/components/common/Index";
import NotFound from "@/app/components/common/NotFound";
import { PortalHostGuard } from "@/app/components/common/PortalHostGuard";
import Login from "@/app/components/auth/Login";
import Register from "@/app/components/auth/Register";
import ForgotPassword from "@/app/components/auth/ForgotPassword";
import ResetPassword from "@/app/components/auth/ResetPassword";
import VerifyEmailSent from "@/app/components/auth/VerifyEmailSent";
import VerifyEmail from "@/app/components/auth/VerifyEmail";
import ContactUs from "@/app/components/common/ContactUs";
import DoctorPublicPage from "@/app/components/common/DoctorPublicPage";
import LegalDocumentPage from "@/app/components/legal/LegalDocumentPage";
import AboutPage from "@/app/components/landing/AboutPage";
import CityRentalPage from "@/app/components/landing/CityRentalPage";
import FAQPage from "@/app/components/landing/FAQPage";
import ContactPage from "@/app/components/landing/ContactPage";
import DeleteAccountPage from "@/app/components/legal/DeleteAccountPage";
import { applyPageMeta, canonicalUrlFor, metaForPath } from "@/app/seo/pageMeta";
import { rentalSeoFromContent } from "@/app/seo/rentalCities";
import { usePublicWebsiteContent } from "@/app/hooks/usePublicWebsiteContent";

import VendorDashboard from "@/app/components/vendor/Dashboard";
import Onboarding from "@/app/components/vendor/Onboarding";
import ServiceAreas from "@/app/components/vendor/ServiceAreas";
import WorkingHours from "@/app/components/vendor/WorkingHours";
import Availability from "@/app/components/vendor/Availability";
import Products from "@/app/components/vendor/Products";
import Inventory from "@/app/components/vendor/Inventory";
import VendorOrderRequests from "@/app/components/vendor/VendorOrderRequests";
import VendorOrders from "@/app/components/vendor/VendorOrders";
import VendorOrderDetail from "@/app/components/vendor/VendorOrderDetail";
import VendorExpirations from "@/app/components/vendor/VendorExpirations";
import Notifications from "@/app/components/vendor/Notifications";
import Settings from "@/app/components/vendor/Settings";
import { VendorOperationsGuard } from "@/app/components/vendor/VendorOperationsGuard";
import { AdminPermissionRoute } from "@/app/guards/AdminPermissionRoute";
import { ADMIN_PERMISSIONS } from "@/app/helpers/adminNav";

import AdminDashboard from "@/app/components/admin/AdminDashboard";
import Verification from "@/app/components/admin/Verification";
import Vendors from "@/app/components/admin/Vendors";
import VendorDetails from "@/app/components/admin/VendorDetails";
import VendorListingPricing from "@/app/components/admin/VendorListingPricing";
import ProductManagement from "@/app/components/admin/ProductManagement";
import ChemicalManagement from "@/app/components/admin/ChemicalManagement";
import AdminDoctors from "@/app/components/admin/AdminDoctors";
import AdminHospitals from "@/app/components/admin/AdminHospitals";
import AdminRentalSetup from "@/app/components/admin/AdminRentalSetup";
import AdminDiscountCodes from "@/app/components/admin/AdminDiscountCodes";
import Admins from "@/app/components/admin/Admins";
import AdminRoles from "@/app/components/admin/AdminRoles";
import AdminCustomers, { AdminCustomerDetail } from "@/app/components/admin/AdminCustomers";
import AuditLogs from "@/app/components/admin/AuditLogs";
import AdminLogin from "@/app/components/admin/AdminLogin";
import SupportManagement from "@/app/components/admin/SupportManagement";
import AdminCustomerChats from "@/app/components/admin/AdminCustomerChats";
import AdminOrders from "@/app/components/admin/AdminOrders";
import AdminExpirations from "@/app/components/admin/AdminExpirations";
import AdminOrderDetail from "@/app/components/admin/AdminOrderDetail";
import { AdminNotifications } from "@/app/components/admin/AdminNotifications";
import AdminSettings from "@/app/components/admin/AdminSettings";
import AdminSmsSettings from "@/app/components/admin/AdminSmsSettings";
import WebsiteContentManagement from "@/app/components/admin/WebsiteContentManagement";
import LegalDocumentsManager from "@/app/components/admin/LegalDocumentsManager";
import LegalAcceptances from "@/app/components/admin/LegalAcceptances";
import LegalDocumentEditor from "@/app/components/admin/LegalDocumentEditor";
import ImpersonationConsume from "@/app/components/auth/ImpersonationConsume";

import CustomerBrowse from "@/app/components/customer/CustomerBrowse";
import CustomerListingDetail from "@/app/components/customer/CustomerListingDetail";
import CustomerCart from "@/app/components/customer/CustomerCart";
import CustomerCheckout from "@/app/components/customer/CustomerCheckout";
import PaymentResultPage from "@/app/components/customer/PaymentResultPage";
import CustomerOrders from "@/app/components/customer/CustomerOrders";
import CustomerOrderDetail from "@/app/components/customer/CustomerOrderDetail";
import CustomerAddresses from "@/app/components/customer/CustomerAddresses";
import CustomerSettings from "@/app/components/customer/CustomerSettings";
import CustomerDashboard from "@/app/components/customer/CustomerDashboard";
import CustomerHomeRedirect from "@/app/components/customer/CustomerHomeRedirect";
import CustomerNotifications from "@/app/components/customer/CustomerNotifications";
import CustomerSupport from "@/app/components/customer/CustomerSupport";
import CustomerLogin from "@/app/components/customer/CustomerLogin";
import CustomerRegister from "@/app/components/customer/CustomerRegister";
import CustomerExpirations from "@/app/components/customer/CustomerExpirations";

const queryClient = new QueryClient();

/** Title, description, and canonical for the open page. The HTML shell defaults to the homepage. */
function CanonicalUrl() {
  const { pathname } = useLocation();
  const { data } = usePublicWebsiteContent();
  useEffect(() => {
    const rental = rentalSeoFromContent(data);
    const url = canonicalUrlFor(pathname, rental);
    document.querySelector('link[rel="canonical"]')?.setAttribute("href", url);
    document.querySelector('meta[property="og:url"]')?.setAttribute("content", url);
    applyPageMeta(metaForPath(pathname, rental));
  }, [pathname, data]);
  return null;
}

/** Keeps old /customer/browse/:id bookmarks working after rename to /shop. */
function LegacyBrowseListingRedirect() {
  const { listingId } = useParams();
  return <Navigate to={`/customer/shop/${encodeURIComponent(listingId ?? "")}`} replace />;
}

const App = () => (
  <QueryClientProvider client={queryClient}>
    <TooltipProvider>
      <Toaster />
      <Sonner />
      <BrowserRouter>
        <AuthProvider>
          <CartProvider>
            <OfflineBanner />
            <BootSplashDismiss />
            <PortalHostGuard>
            <StandalonePortalLoader />
            <CanonicalUrl />
            <Routes>
            <Route path="/" element={<Index />} />
            <Route path="/login" element={<Login />} />
            <Route path="/register" element={<Register />} />
            <Route path="/admin/login" element={<AdminLogin />} />
            <Route path="/admin/register" element={<Navigate to="/admin/login" replace />} />
            <Route path="/impersonation/consume" element={<ImpersonationConsume />} />
            <Route path="/forgot-password" element={<ForgotPassword />} />
            <Route path="/reset-password" element={<ResetPassword />} />
            <Route path="/verify-email-sent" element={<VerifyEmailSent />} />
            <Route path="/verify-email" element={<VerifyEmail />} />
            <Route path="/terms-and-conditions" element={<LegalDocumentPage slug="terms-of-use" />} />
            <Route path="/privacy-policy" element={<LegalDocumentPage slug="privacy-policy" />} />
            <Route path="/delete-account" element={<DeleteAccountPage />} />
            <Route path="/vendor-seller-policy" element={<LegalDocumentPage slug="vendor-seller-policy" />} />
            <Route path="/rental-and-purchase-policy" element={<LegalDocumentPage slug="rental-and-purchase-policy" />} />
            <Route path="/cancellation-refund-policy" element={<LegalDocumentPage slug="cancellation-refund-policy" />} />
            <Route path="/shipping-delivery-policy" element={<LegalDocumentPage slug="shipping-delivery-policy" />} />
            <Route path="/grievance-redressal-policy" element={<LegalDocumentPage slug="grievance-redressal-policy" />} />
            <Route path="/about" element={<AboutPage />} />
            <Route path="/faq" element={<FAQPage />} />
            <Route path="/faqs" element={<Navigate to="/faq" replace />} />
            <Route path="/rent" element={<CityRentalPage />} />
            <Route path="/rent/:citySlug" element={<CityRentalPage />} />
            <Route path="/contact" element={<ContactPage />} />
            <Route path="/contact-us" element={<ContactPage />} />
            <Route path="/dr/:code" element={<DoctorPublicPage />} />

            <Route path="/vendor" element={<AppShell variant="vendor" />}>
              <Route index element={<VendorDashboard />} />
              <Route path="onboarding" element={<Onboarding />} />
              <Route path="service-areas" element={<ServiceAreas />} />
              {/* Temporarily disabled */}
              {/* <Route path="working-hours" element={<WorkingHours />} /> */}
              {/* <Route path="availability" element={<Availability />} /> */}
              <Route path="products" element={<VendorOperationsGuard><Products /></VendorOperationsGuard>} />
              <Route path="inventory" element={<VendorOperationsGuard><Inventory /></VendorOperationsGuard>} />
              <Route path="order-requests" element={<VendorOperationsGuard><VendorOrderRequests /></VendorOperationsGuard>} />
              <Route path="orders" element={<VendorOperationsGuard><VendorOrders /></VendorOperationsGuard>} />
              <Route path="orders/:orderId" element={<VendorOperationsGuard><VendorOrderDetail /></VendorOperationsGuard>} />
              <Route path="expirations" element={<VendorOperationsGuard><VendorExpirations /></VendorOperationsGuard>} />
              <Route path="notifications" element={<Notifications />} />
              <Route path="settings" element={<Settings />} />
              {/* Legacy customer↔vendor chats removed — vendors use BlinksMed Support (FAB). */}
              <Route path="chats" element={<Navigate to="/vendor" replace />} />
            </Route>

            <Route path="/admin" element={<AppShell variant="admin" />}>
              <Route index element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.dashboardView}><AdminDashboard /></AdminPermissionRoute>} />
              <Route path="verification" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.vendorsVerify}><Verification /></AdminPermissionRoute>} />
              <Route path="vendors" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.vendorsView}><Vendors /></AdminPermissionRoute>} />
              <Route path="vendors/:vendorId" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.vendorsView}><VendorDetails /></AdminPermissionRoute>} />
              <Route path="vendors/:vendorId/listings/:listingId" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.vendorsView}><VendorListingPricing /></AdminPermissionRoute>} />
              <Route path="products" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><ProductManagement /></AdminPermissionRoute>} />
              <Route path="rental-setup" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><AdminRentalSetup /></AdminPermissionRoute>} />
              <Route path="discount-codes" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><AdminDiscountCodes /></AdminPermissionRoute>} />
              <Route path="rental-durations" element={<Navigate to="/admin/rental-setup" replace />} />
              <Route
                path="rental-duration-icons"
                element={<Navigate to="/admin/rental-setup?tab=icons" replace />}
              />
              <Route path="chemicals" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><ChemicalManagement /></AdminPermissionRoute>} />
              <Route path="doctors" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><AdminDoctors /></AdminPermissionRoute>} />
              <Route path="hospitals" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><AdminHospitals /></AdminPermissionRoute>} />
              <Route path="admins" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.adminsManage}><Admins /></AdminPermissionRoute>} />
              <Route path="roles" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.rolesManage}><AdminRoles /></AdminPermissionRoute>} />
              <Route path="customers" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.customersView}><AdminCustomers /></AdminPermissionRoute>} />
              <Route path="customers/:customerId" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.customersView}><AdminCustomerDetail /></AdminPermissionRoute>} />
              <Route path="audit-logs" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.auditView}><AuditLogs /></AdminPermissionRoute>} />
              <Route path="support" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.supportManage}><SupportManagement /></AdminPermissionRoute>} />
              <Route path="customer-chats" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.supportManage}><AdminCustomerChats /></AdminPermissionRoute>} />
              <Route path="orders" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.ordersView}><AdminOrders /></AdminPermissionRoute>} />
              <Route path="orders/:orderId" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.ordersView}><AdminOrderDetail /></AdminPermissionRoute>} />
              <Route path="expirations" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.ordersView}><AdminExpirations /></AdminPermissionRoute>} />
              <Route path="notifications" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.notificationsView}><AdminNotifications /></AdminPermissionRoute>} />
              <Route path="settings" element={<AdminSettings />} />
              <Route path="sms-settings" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.adminsManage}><AdminSmsSettings /></AdminPermissionRoute>} />
              <Route path="website-content" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement /></AdminPermissionRoute>} />
              <Route path="website-content/home" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="home" /></AdminPermissionRoute>} />
              <Route path="website-content/about" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="about" /></AdminPermissionRoute>} />
              <Route path="website-content/services" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="services" /></AdminPermissionRoute>} />
              <Route path="website-content/how-it-works" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="how-it-works" /></AdminPermissionRoute>} />
              <Route path="website-content/rent-or-buy" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="rent-or-buy" /></AdminPermissionRoute>} />
              <Route path="website-content/cities" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="cities" /></AdminPermissionRoute>} />
              <Route path="website-content/faq" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="faq" /></AdminPermissionRoute>} />
              <Route path="website-content/contact" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="contact" /></AdminPermissionRoute>} />
              <Route path="website-content/legal" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><LegalDocumentsManager /></AdminPermissionRoute>} />
              <Route path="website-content/legal/acceptances" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><LegalAcceptances /></AdminPermissionRoute>} />
              <Route path="website-content/legal/:id" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><LegalDocumentEditor /></AdminPermissionRoute>} />
              <Route path="website-content/settings" element={<AdminPermissionRoute permission={ADMIN_PERMISSIONS.catalogManage}><WebsiteContentManagement initialTab="settings" /></AdminPermissionRoute>} />
            </Route>

            <Route path="/payment/result" element={<PaymentResultPage />} />
            <Route path="/customer/login" element={<CustomerLogin />} />
            <Route path="/customer/register" element={<CustomerRegister />} />

            <Route path="/customer" element={<AppShell variant="customer" />}>
              <Route index element={<CustomerHomeRedirect />} />
              <Route path="dashboard" element={<CustomerDashboard />} />
              <Route path="shop" element={<CustomerBrowse />} />
              <Route path="shop/:listingId" element={<CustomerListingDetail />} />
              <Route path="browse" element={<Navigate to="/customer/shop" replace />} />
              <Route path="browse/:listingId" element={<LegacyBrowseListingRedirect />} />
              <Route path="cart" element={<CustomerCart />} />
              <Route path="checkout" element={<CustomerCheckout />} />
              <Route path="orders" element={<CustomerOrders />} />
              <Route path="orders/:orderId" element={<CustomerOrderDetail />} />
              <Route path="expirations" element={<CustomerExpirations />} />
              <Route path="addresses" element={<CustomerAddresses />} />
              <Route path="notifications" element={<CustomerNotifications />} />
              <Route path="support" element={<CustomerSupport />} />
              <Route path="settings" element={<CustomerSettings />} />
              <Route path="profile" element={<Navigate to="/customer/settings" replace />} />
            </Route>

            <Route path="*" element={<NotFound />} />
          </Routes>
            </PortalHostGuard>
          </CartProvider>
        </AuthProvider>
      </BrowserRouter>
    </TooltipProvider>
  </QueryClientProvider>
);

export default App;


