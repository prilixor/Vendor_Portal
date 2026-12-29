import { useEffect, useMemo, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "react-router-dom";
import { customerApi } from "@/app/services/customerApi";
import type { PlaceCustomerOrdersResultApi } from "@/app/services/customerApi";
import { estimateCartLineRent, useCart } from "@/app/contexts/CartContext";
import { useAuth } from "@/app/guards/AuthContext";
import { openHostedPaymentPage, openRazorpayCheckout } from "@/app/helpers/razorpayCheckout";
import { Button } from "@/app/components/ui/button";
import { Card, CardContent, CardHeader } from "@/app/components/ui/card";
import { Label } from "@/app/components/ui/label";
import { Input } from "@/app/components/ui/input";
import { RadioGroup, RadioGroupItem } from "@/app/components/ui/radio-group";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/app/components/ui/select";
import { toast } from "sonner";
import { Loader2, Plus, FileText, MapPin, Lock, Trash2 } from "lucide-react";
import { cn, resolveItemImageUrl, retryOriginalOnImageError } from "@/app/helpers/utils";
import { RentExceedsBuyDialog } from "@/app/components/shared/RentExceedsBuyDialog";
import { TakePhotoButton } from "@/app/components/shared/TakePhotoButton";
import { BackLink } from "@/app/components/shared/BackLink";
import { StruckPrice } from "@/app/components/shared/RentalPeriodPlanDropdown";
import { buildGstSummary } from "@/app/helpers/gstLabel";
import { dayPlanTitle } from "@/app/helpers/rentalDurationIcons";
import { formatRentalDuration } from "@/app/helpers/rentalPeriod";
import { lastShopHref } from "@/app/helpers/customerShopBrowse";
import { getUserFriendlyMessage } from "@/app/utils/errorMessages";
import { LegalAgreeCheckbox } from "@/app/components/legal/LegalAgreeCheckbox";

type DeliveryChoice = "standard" | "express" | "vendor_pickup";

/** Temporary: hide Vendor pickup from checkout UI (keep code for later). */
const SHOW_VENDOR_PICKUP_OPTION = false;

/** Hide Standard / Express. Checkout always places a standard delivery. */
const SHOW_DELIVERY_SPEED_OPTIONS = false;

function formatAddressOption(a: { label?: string | null; line1: string; city: string }): string {
  const tail = `${a.line1}, ${a.city}`;
  return a.label?.trim() ? `${a.label.trim()} — ${tail}` : tail;
}

function formatCheckoutInr(value: number): string {
  return `₹${Number(value || 0).toLocaleString("en-IN", { maximumFractionDigits: 0 })}`;
}

/** Payment window closed without paying; the order was kept as "Payment pending". */
class PaymentPendingError extends Error {}

function hasPrescriptionFiles(files?: File[]) {
  return (files?.length ?? 0) > 0;
}

const CustomerCheckout = () => {
  const navigate = useNavigate();
  const { user, isHydrating } = useAuth();
  const queryClient = useQueryClient();
  const { lines, totalEstimatedRent, clear, updateLine } = useCart();
  const [addressId, setAddressId] = useState<string>("");
  const [deliveryChoice, setDeliveryChoice] = useState<DeliveryChoice>("standard");
  const selectedDelivery: DeliveryChoice = SHOW_DELIVERY_SPEED_OPTIONS ? deliveryChoice : "standard";
  const [hasInitializedAddress, setHasInitializedAddress] = useState(false);
  const [failedLines, setFailedLines] = useState<PlaceCustomerOrdersResultApi["failedLines"]>([]);
  const [prescriptionFiles, setPrescriptionFiles] = useState<Record<string, File[]>>({});
  const [acceptedLegal, setAcceptedLegal] = useState(false);
  const [acceptedPrescriptionLegal, setAcceptedPrescriptionLegal] = useState(false);
  const prescriptionFilesWerePresent = useRef(false);
  const [discountDraft, setDiscountDraft] = useState("");
  const [appliedDiscountCode, setAppliedDiscountCode] = useState("");
  const [openingPayment, setOpeningPayment] = useState(false);
  const [rentToBuyOpen, setRentToBuyOpen] = useState(false);
  const [rentToBuySuggestion, setRentToBuySuggestion] = useState<{
    listingId: string;
    listingTitle: string;
    rentAmount: number;
    buyAmount: number;
  } | null>(null);

  useEffect(() => {
    if (isHydrating) return;
    if (user?.role !== "customer") {
      navigate("/customer/login", { replace: true, state: { from: "/customer/checkout" } });
    }
  }, [isHydrating, user, navigate]);

  const needsPrescription = lines.some((l) => l.prescriptionRequired);
  const sharingHealthData = lines.some(
    (l) => l.prescriptionRequired && hasPrescriptionFiles(prescriptionFiles[l.listingId]),
  );
  const prescriptionConsentLocked = sharingHealthData;
  const prescriptionConsentAgreed = prescriptionConsentLocked || acceptedPrescriptionLegal;

  useEffect(() => {
    if (sharingHealthData) {
      prescriptionFilesWerePresent.current = true;
      if (!acceptedPrescriptionLegal) setAcceptedPrescriptionLegal(true);
      return;
    }
    if (!prescriptionFilesWerePresent.current) return;
    prescriptionFilesWerePresent.current = false;
    setAcceptedPrescriptionLegal(false);
  }, [sharingHealthData, acceptedPrescriptionLegal]);

  const addPrescriptionFiles = (listingId: string, incoming: FileList | File[]) => {
    if (!prescriptionConsentAgreed) {
      toast.error("Please agree to the Privacy Policy before uploading a prescription.");
      return;
    }
    const next = Array.from(incoming).filter((f) => f.size <= 5 * 1024 * 1024);
    if (next.length === 0) return;
    setPrescriptionFiles((prev) => {
      const merged = [...(prev[listingId] || []), ...next].slice(0, 3);
      return { ...prev, [listingId]: merged };
    });
  };

  const removePrescriptionFile = (listingId: string, index: number) => {
    setPrescriptionFiles((prev) => ({
      ...prev,
      [listingId]: (prev[listingId] || []).filter((_, i) => i !== index),
    }));
  };

  const { data: addresses } = useQuery({
    queryKey: ["customer-addresses"],
    queryFn: () => customerApi.getAddresses(),
    enabled: user?.role === "customer",
  });

  useEffect(() => {
    if (addresses && !hasInitializedAddress) {
      const defaultAddr = addresses.find((a) => a.isDefault);
      if (defaultAddr) {
        setAddressId(defaultAddr.id);
      }
      setHasInitializedAddress(true);
    }
  }, [addresses, hasInitializedAddress]);

  const totalDeposit = useMemo(
    () => lines.reduce((sum, l) => sum + (l.orderType === "buy" ? 0 : l.securityDeposit * l.quantity), 0),
    [lines],
  );

  const quotePayload = useMemo(
    () => ({
      deliveryOption: selectedDelivery,
      customerAddressId: addressId || undefined,
      discountCode: appliedDiscountCode || undefined,
      lines: lines.map((l) => ({
        listingId: l.listingId,
        quantity: l.quantity,
        rentalDays: l.rentalDays,
        rentalPeriodUnit: l.rentalPeriodUnit,
        orderType: l.orderType,
        productVariantId: l.productVariantId || undefined,
        ...(l.rentalPricingPlanId
          ? {
              rentalPricingPlanId: l.rentalPricingPlanId,
            }
          : {}),
        ...(l.prescriptionRequired && (prescriptionFiles[l.listingId]?.length ?? 0) > 0
          ? { hasPrescriptionFile: true }
          : {}),
      })),
    }),
    [addressId, selectedDelivery, lines, prescriptionFiles, appliedDiscountCode],
  );

  const { data: quote, isFetching: quoteLoading, error: quoteError } = useQuery({
    queryKey: ["customer-order-quote", addressId, selectedDelivery, lines, appliedDiscountCode],
    queryFn: () => customerApi.quoteOrders(quotePayload),
    enabled: user?.role === "customer" && lines.length > 0,
    retry: false,
  });

  const expressFee = quote?.expressFeeAmount ?? 0;
  const distanceFee = quote?.distanceFeeAmount ?? 0;
  const serviceFee = quote?.serviceFeeAmount ?? 0;
  const gstAmount = quote?.gstAmount ?? 0;
  const gstSummary = buildGstSummary(gstAmount, quote?.gstLines ?? []);
  const grandTotal = quote?.totalAmount ?? (totalEstimatedRent + totalDeposit + serviceFee + gstAmount);

  const placeMutation = useMutation({
    mutationFn: async () => {
      const checkout = await customerApi.createCheckout({
        deliveryOption: selectedDelivery,
        customerAddressId: addressId || undefined,
        acceptedLegal,
        acceptedPrescriptionLegal: sharingHealthData ? prescriptionConsentAgreed : false,
        sourceSurface: "customer_web",
        discountCode: appliedDiscountCode || undefined,
        lines: lines.map((l) => ({
          listingId: l.listingId,
          quantity: l.quantity,
          rentalDays: l.rentalDays,
          rentalPeriodUnit: l.rentalPeriodUnit,
          orderType: l.orderType,
          productVariantId: l.productVariantId || undefined,
          ...(l.rentalPricingPlanId
            ? {
                rentalPricingPlanId: l.rentalPricingPlanId,
              }
            : {}),
          ...(l.prescriptionRequired && (prescriptionFiles[l.listingId]?.length ?? 0) > 0
            ? { hasPrescriptionFile: true }
            : {}),
        })),
      });

      if (!checkout.orders?.length) {
        return { checkout, paid: false as const, uploadErrors: [] as string[] };
      }

      const uploadErrors: string[] = [];
      for (const order of checkout.orders) {
        const files = prescriptionFiles[order.listingId] || [];
        for (const file of files) {
          try {
            await customerApi.uploadOrderPrescription(order.id, file, {
              acceptedPrescriptionLegal: prescriptionConsentAgreed,
              uploadSource: "checkout",
            });
          } catch {
            uploadErrors.push(order.orderNumber);
          }
        }
      }

      if (checkout.paymentLinkUrl && !checkout.razorpayOrderId) {
        setOpeningPayment(true);
        clear();
        queryClient.invalidateQueries({ queryKey: ["customer-orders"] });
        queryClient.invalidateQueries({ queryKey: ["customer-order-summaries"] });
        await openHostedPaymentPage(checkout.paymentLinkUrl);
        return { checkout, paid: false as const, uploadErrors };
      }

      if (!checkout.razorpayOrderId) {
        throw new Error("Payment could not be started. Please try again.");
      }

      let payment;
      try {
        payment = await openRazorpayCheckout({
          key: checkout.razorpayKeyId,
          amountPaise: Math.round(Number(checkout.amount) * 100),
          currency: checkout.currency || "INR",
          orderId: checkout.razorpayOrderId,
          description: `Pay for ${checkout.orders.length} order(s)`,
          prefill: {
            name: user?.name || undefined,
            email: user?.email || undefined,
          },
        });
      } catch (err) {
        // The payment window was closed without paying. The order is saved as "Payment pending":
        // the items are now in that order, so empty the cart (no duplicate on retry) and let the
        // customer pay again from My Orders. Unpaid orders expire on their own after a while.
        clear();
        queryClient.invalidateQueries({ queryKey: ["customer-orders"] });
        queryClient.invalidateQueries({ queryKey: ["customer-order-summaries"] });
        toast.info("Payment not completed. Your order is saved as Payment pending. Tap Pay now to finish it.");
        navigate("/customer/orders");
        throw new PaymentPendingError(err instanceof Error ? err.message : "Payment cancelled.");
      }

      const verified = await customerApi.verifyCheckout({
        checkoutSessionId: checkout.checkoutSessionId,
        razorpayOrderId: payment.razorpay_order_id,
        razorpayPaymentId: payment.razorpay_payment_id,
        razorpaySignature: payment.razorpay_signature,
      });

      return { checkout: verified, paid: true as const, uploadErrors };
    },
    onSuccess: (result) => {
      const placedCount = result.checkout.orders.length;
      const failedCount = result.checkout.failedLines.length;
      setFailedLines(failedCount > 0 ? result.checkout.failedLines : []);
      if (placedCount === 0) {
        const failedDetails = result.checkout.failedLines.map((l) => l.message).join(", ");
        toast.error(`No orders placed. Reason: ${failedDetails || "Unknown error"}`);
        return;
      }

      if (!result.paid) {
        toast.error("Unable to start payment for these items.");
        return;
      }

      if (result.uploadErrors.length > 0) {
        toast.error(
          `Order placed, but the prescription could not be uploaded for ${[...new Set(result.uploadErrors)].join(", ")}. You can add it from the order page.`,
        );
      }

      if (failedCount > 0) {
        toast.success(`Paid ${placedCount} order(s). Some lines failed: ${result.checkout.failedLines.map((l) => l.message).join(", ")}`);
      } else {
        toast.success(`Payment successful. ${placedCount} order(s) submitted.`);
      }

      clear();
      queryClient.invalidateQueries({ queryKey: ["customer-orders"] });
      queryClient.invalidateQueries({ queryKey: ["customer-order-summaries"] });
      queryClient.invalidateQueries({ queryKey: ["customer-dashboard-summary"] });
      navigate("/customer/orders");
    },
    onError: (err: Error) => {
      if (err instanceof PaymentPendingError) return; // already told the customer and moved to My Orders
      toast.error(getUserFriendlyMessage(err, "Unable to complete payment. Please try again."));
    },
  });

  useEffect(() => {
    if (!quote?.buySuggestions?.length) return;
    // API only suggests when Buy is enabled. Skip lines explicitly marked rent-only.
    const stillRent = quote.buySuggestions.find((s) =>
      lines.some(
        (l) => l.listingId === s.listingId && l.orderType === "rent" && l.isBuyEnabled !== false,
      ),
    );
    if (!stillRent) return;
    setRentToBuySuggestion({
      listingId: stillRent.listingId,
      listingTitle: stillRent.listingTitle,
      rentAmount: stillRent.rentAmount,
      buyAmount: stillRent.buyAmount,
    });
    setRentToBuyOpen(true);
  }, [quote?.buySuggestions, lines]);

  if (isHydrating || user?.role !== "customer") {
    return (
      <div className="flex min-h-[40vh] items-center justify-center text-sm text-muted-foreground">
        Redirecting to sign in…
      </div>
    );
  }

  if (openingPayment) {
    return (
      <div className="flex min-h-[60vh] items-center justify-center">
        <div className="w-full max-w-md rounded-2xl border border-border bg-card px-8 py-10 text-center shadow-sm">
          <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-full bg-primary/10 text-primary">
            <Lock className="h-5 w-5" />
          </div>
          <h1 className="mt-5 text-xl font-semibold tracking-tight">Secure payment</h1>
          <p className="mt-2 text-sm leading-relaxed text-muted-foreground">
            Taking you to the payment page. Please keep this window open.
          </p>
          <div className="mt-6 flex items-center justify-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Please wait
          </div>
        </div>
      </div>
    );
  }

  if (lines.length === 0) {
    return (
      <div className="space-y-4">
        <p className="text-sm text-muted-foreground">Your cart is empty.</p>
        <Button asChild variant="outline">
          <Link to={lastShopHref()}>Continue shopping</Link>
        </Button>
      </div>
    );
  }

  return (
    <div className="space-y-8">
      <div>
        <BackLink to="/customer/cart" label="Back to cart" />
        <h1 className="mt-1 text-2xl font-bold tracking-tight">Checkout</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          Confirm delivery details and place your rental request.
        </p>
      </div>

      {quoteError && (
        <div className="rounded-xl border border-destructive/50 bg-destructive/5 p-4 text-sm text-destructive shadow-sm">
          <p className="font-bold flex items-center gap-2">
            <span className="h-2 w-2 rounded-full bg-destructive animate-pulse" />
            Unable to continue checkout
          </p>
          <p className="mt-1 text-muted-foreground ml-4">
            {getUserFriendlyMessage(
              quoteError,
              "Please review your delivery address and cart, then try again.",
            )}
          </p>
        </div>
      )}

      {failedLines.length > 0 && (
        <div className="rounded-xl border border-amber-300 bg-amber-50 p-4 text-sm shadow-sm dark:border-amber-500/40 dark:bg-amber-500/10">
          <p className="font-bold text-amber-900 dark:text-amber-200">Some items could not be placed</p>
          <div className="mt-2 space-y-3">
            {failedLines.map((l, ix) => (
              <div key={`failed-${l.listingId}-${ix}`} className="space-y-1.5">
                <p className="text-amber-900/90 dark:text-amber-100/90">
                  {getUserFriendlyMessage(l.message, "This item could not be ordered. Please update your cart and try again.")}
                </p>
                {l.variantSuggestions?.length ? (
                  <div className="flex flex-wrap items-center gap-1.5">
                    <span className="text-xs font-medium text-amber-800/80 dark:text-amber-200/80">Available sizes:</span>
                    {l.variantSuggestions.map((s) => (
                      <span
                        key={`sugg-${s.productVariantId}`}
                        className="rounded-md border border-amber-400 bg-white px-2 py-1 text-xs font-semibold text-amber-900 dark:bg-transparent dark:text-amber-100"
                      >
                        {s.sizeValue} {s.sizeUnit} · ₹{s.buyPrice.toFixed(0)} · {s.availableQuantity} in stock
                      </span>
                    ))}
                  </div>
                ) : null}
              </div>
            ))}
          </div>
          <p className="mt-2 text-xs text-amber-800/80 dark:text-amber-200/80">
            Update the packaging size or quantity in your cart, then try again.
          </p>
        </div>
      )}

      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_minmax(280px,380px)] lg:items-start">
        <div className="space-y-6">
          <Card className="border-border/80 shadow-sm">
            <CardHeader className="pb-4">
              <p className="text-base font-semibold">Delivery address</p>
            </CardHeader>
            <CardContent className="space-y-3">
              {(addresses ?? []).length === 0 ? (
                <div className="space-y-3 rounded-xl border border-destructive/40 bg-destructive/5 p-4">
                  <div>
                    <p className="text-sm font-semibold text-foreground">No delivery address yet</p>
                    <p className="mt-1 text-xs text-muted-foreground">
                      Add an address with a map pin to continue checkout.
                    </p>
                  </div>
                  <Button asChild className="w-full sm:w-auto">
                    <Link to="/customer/addresses">
                      <Plus className="mr-2 h-4 w-4" />
                      Add Address
                    </Link>
                  </Button>
                </div>
              ) : (
                <>
                  <div className="space-y-2">
                    <div className="flex items-center justify-between gap-3">
                      <Label htmlFor="checkout-address" required>
                        Saved address
                      </Label>
                      <Button variant="outline" size="sm" className="h-8 shrink-0 rounded-lg font-medium" asChild>
                        <Link to="/customer/addresses">
                          <MapPin className="h-3.5 w-3.5" />
                          Manage addresses
                        </Link>
                      </Button>
                    </div>
                    <Select
                      value={addressId || "none"}
                      onValueChange={(v) => setAddressId(v === "none" ? "" : v)}
                    >
                      <SelectTrigger id="checkout-address" className="h-11 w-full">
                        <SelectValue placeholder="Select address" />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="none">None</SelectItem>
                        {(addresses ?? []).map((a) => (
                          <SelectItem key={a.id} value={a.id}>
                            {formatAddressOption(a)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </div>
                </>
              )}
            </CardContent>
          </Card>

          <Card className="border-border/80 shadow-sm">
            <CardHeader className="pb-4">
              <p className="text-base font-semibold">
                {SHOW_DELIVERY_SPEED_OPTIONS ? "Delivery option" : "Delivery"}
              </p>
            </CardHeader>
            <CardContent className="pt-0">
              {SHOW_DELIVERY_SPEED_OPTIONS ? (
              <RadioGroup
                value={deliveryChoice}
                onValueChange={(v) => setDeliveryChoice(v as DeliveryChoice)}
                className="divide-y rounded-xl border border-border"
              >
                <label
                  htmlFor="delivery-standard"
                  className={cn(
                    "flex cursor-pointer items-center justify-between gap-4 px-4 py-3.5 transition-colors",
                    "hover:bg-muted/40",
                  )}
                >
                  <div className="flex items-center gap-3">
                    <RadioGroupItem value="standard" id="delivery-standard" />
                    <span className="text-sm font-medium">Standard (2-3 days)</span>
                  </div>
                  <span className="shrink-0 text-sm text-muted-foreground">Included</span>
                </label>
                <label
                  htmlFor="delivery-express"
                  className={cn(
                    "flex cursor-pointer items-center justify-between gap-4 px-4 py-3.5 transition-colors",
                    "hover:bg-muted/40",
                  )}
                >
                  <div className="flex items-center gap-3">
                    <RadioGroupItem value="express" id="delivery-express" />
                    <span className="text-sm font-medium">Express (next-day)</span>
                  </div>
                  <span className="shrink-0 text-sm font-medium tabular-nums text-muted-foreground">
                    Dynamic
                  </span>
                </label>
                {SHOW_VENDOR_PICKUP_OPTION && (
                  <label
                    htmlFor="delivery-pickup"
                    className={cn(
                      "flex cursor-pointer items-center justify-between gap-4 px-4 py-3.5 transition-colors",
                      "hover:bg-muted/40",
                    )}
                  >
                    <div className="flex items-center gap-3">
                      <RadioGroupItem value="vendor_pickup" id="delivery-pickup" />
                      <span className="text-sm font-medium">Pickup in person</span>
                    </div>
                    <span className="shrink-0 text-sm text-muted-foreground">Free</span>
                  </label>
                )}
              </RadioGroup>
              ) : (
                <div className="rounded-xl border border-border bg-muted/40 px-4 py-3.5">
                  <p className="text-sm leading-relaxed text-foreground">
                    We&apos;ll deliver to the address you selected. The vendor confirms the delivery time after accepting your request, and your rental starts on delivery.
                  </p>
                </div>
              )}
            </CardContent>
          </Card>

          {needsPrescription && (
            <Card className="overflow-hidden border-teal-200 bg-card shadow-sm dark:border-teal-500/30">
              <div className="flex items-start gap-3 border-b border-teal-100/70 bg-teal-50/70 px-5 py-4 dark:border-teal-500/20 dark:bg-teal-500/10">
                <FileText className="mt-0.5 h-5 w-5 shrink-0 text-teal-700 dark:text-teal-300" />
                <div>
                  <h3 className="font-semibold text-teal-950 dark:text-teal-50">Prescription (optional)</h3>
                  <p className="mt-0.5 text-sm leading-relaxed text-teal-800/80 dark:text-teal-200/80">
                    Upload a prescription image or PDF. You can skip this and still place the order.
                  </p>
                </div>
              </div>
              <div className="space-y-2 border-b border-border/60 px-5 py-4">
                <LegalAgreeCheckbox
                  surface="customer_web"
                  screen="prescription"
                  agreed={prescriptionConsentAgreed}
                  onAgreedChange={setAcceptedPrescriptionLegal}
                  disabled={prescriptionConsentLocked}
                  prefix="I consent to the"
                  id="checkout-prescription-terms"
                />
                {!prescriptionConsentAgreed ? (
                  <p className="text-xs text-muted-foreground">
                    Agree to the Privacy Policy before a prescription can be uploaded.
                  </p>
                ) : null}
              </div>
              <div className="divide-y divide-border/60">
                {lines.map((l) => {
                  if (!l.prescriptionRequired) return null;
                  const files = prescriptionFiles[l.listingId] || [];

                  return (
                    <div key={l.listingId} className="px-5 py-4 flex flex-col gap-3">
                      <p className="font-medium">{l.title}</p>

                      <div className="space-y-2">
                        {files.length > 0 && (
                          <ul className="space-y-1.5">
                            {files.map((file, index) => (
                              <li
                                key={`${file.name}-${file.size}-${index}`}
                                className="flex items-center gap-2 rounded-md border border-teal-200/70 bg-teal-50/60 px-2.5 py-1.5 text-[13px] dark:border-teal-500/30 dark:bg-teal-500/10"
                              >
                                <FileText className="h-4 w-4 shrink-0 text-teal-700 dark:text-teal-300" />
                                <span className="min-w-0 flex-1 truncate">{file.name}</span>
                                <Button
                                  type="button"
                                  variant="ghost"
                                  size="icon"
                                  className="h-8 w-8 shrink-0 text-muted-foreground hover:text-destructive"
                                  onClick={() => removePrescriptionFile(l.listingId, index)}
                                  aria-label={`Remove ${file.name}`}
                                >
                                  <Trash2 className="h-4 w-4" />
                                </Button>
                              </li>
                            ))}
                          </ul>
                        )}
                        {files.length < 3 && (
                          <div className="flex flex-wrap gap-2">
                            <input
                              id={`checkout-rx-${l.listingId}`}
                              type="file"
                              accept="image/jpeg,image/png,image/webp,application/pdf,.pdf,.jpg,.jpeg,.png,.webp"
                              className="sr-only"
                              multiple
                              disabled={!prescriptionConsentAgreed}
                              onChange={(e) => {
                                if (e.target.files?.length) addPrescriptionFiles(l.listingId, e.target.files);
                                e.target.value = "";
                              }}
                            />
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              className="h-8"
                              disabled={!prescriptionConsentAgreed}
                              onClick={() => document.getElementById(`checkout-rx-${l.listingId}`)?.click()}
                            >
                              <Plus className="mr-1.5 h-3.5 w-3.5" />
                              {files.length > 0 ? "Add another file" : "Upload prescription"}
                            </Button>
                            <TakePhotoButton
                              className="h-8"
                              disabled={!prescriptionConsentAgreed}
                              onFile={(file) => addPrescriptionFiles(l.listingId, [file])}
                            />
                          </div>
                        )}
                      </div>
                    </div>
                  );
                })}
              </div>
            </Card>
          )}
        </div>

        <Card className="h-fit border-border/80 shadow-sm lg:sticky lg:top-4">
          <CardHeader className="pb-4">
            <p className="text-lg font-semibold">Order summary</p>
          </CardHeader>
          <CardContent className="space-y-4">
            <div className="space-y-4 text-sm">
              {lines.map((l) => {
                const imageUrl = resolveItemImageUrl(l);
                const isPlanBased = !!l.rentalPricingPlanId && l.rentalFinalPrice != null;
                const hasDiscount =
                  isPlanBased &&
                  l.rentalNormalPrice != null &&
                  Number(l.rentalNormalPrice) > Number(l.rentalFinalPrice);
                return (
                <div key={l.listingId} className="flex items-start justify-between gap-3">
                  <div className="flex min-w-0 items-start gap-3">
                    {imageUrl ? (
                      <img
                        src={imageUrl}
                        alt={l.title}
                        className="h-11 w-11 shrink-0 rounded-md object-cover border border-border/40 bg-muted"
                        onError={retryOriginalOnImageError}
                      />
                    ) : (
                      <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-md border border-border/40 bg-muted text-[10px] text-muted-foreground">
                        No Img
                      </div>
                    )}
                    <div className="min-w-0">
                      <p className="leading-snug">
                        <span className="font-medium tabular-nums">{l.quantity}</span>
                        <span className="text-muted-foreground"> × </span>
                        <span className="font-medium">{l.title}</span>
                      </p>
                      {l.orderType === "rent" && isPlanBased ? (
                        <div className="mt-1 space-y-0.5">
                          <p className="text-xs font-medium text-foreground">
                            {dayPlanTitle(Number(l.rentalDurationDays ?? l.rentalDays ?? 0))}
                          </p>
                          {hasDiscount ? (
                            <p className="flex flex-wrap items-baseline gap-x-1.5 tabular-nums">
                              <StruckPrice className="text-[11px] font-semibold text-rose-500 dark:text-rose-400">
                                {formatCheckoutInr(Number(l.rentalNormalPrice))}
                              </StruckPrice>
                              <span className="text-sm font-semibold text-foreground">
                                {formatCheckoutInr(Number(l.rentalFinalPrice))}
                              </span>
                              <span className="text-[11px] text-muted-foreground">each</span>
                            </p>
                          ) : l.rentalFinalPrice != null ? (
                            <p className="text-xs font-medium tabular-nums text-foreground">
                              {formatCheckoutInr(Number(l.rentalFinalPrice))} each
                            </p>
                          ) : null}
                          <p className="text-[11px] text-muted-foreground">Starts on delivery</p>
                        </div>
                      ) : null}
                    </div>
                  </div>
                  <span className="shrink-0 pt-0.5 font-semibold tabular-nums">
                    {formatCheckoutInr(estimateCartLineRent(l))}
                  </span>
                </div>
                );
              })}
            </div>

              <div className="space-y-2 border-t pt-4">
                <Label htmlFor="checkout-discount-code">Discount code</Label>
                <div className="flex gap-2">
                  <Input
                    id="checkout-discount-code"
                    value={discountDraft}
                    onChange={(event) => setDiscountDraft(event.target.value.toUpperCase())}
                    placeholder="Enter code"
                    autoComplete="off"
                  />
                  <Button
                    type="button"
                    variant="outline"
                    onClick={() => setAppliedDiscountCode(discountDraft.trim())}
                    disabled={!discountDraft.trim() || quoteLoading}
                  >
                    Apply
                  </Button>
                </div>
                {appliedDiscountCode && quote?.discountMessage ? (
                  <p className="text-xs text-destructive">{quote.discountMessage}</p>
                ) : null}
                {!appliedDiscountCode && quote?.publicDiscountLabel ? (
                  <button
                    type="button"
                    className="text-left text-xs font-medium text-primary"
                    onClick={() => {
                      const code = quote.publicDiscountCode ?? "";
                      setDiscountDraft(code);
                      setAppliedDiscountCode(code);
                    }}
                  >
                    {quote.publicDiscountLabel}
                  </button>
                ) : null}
                {appliedDiscountCode ? (
                  <button
                    type="button"
                    className="text-xs text-muted-foreground underline"
                    onClick={() => {
                      setAppliedDiscountCode("");
                      setDiscountDraft("");
                    }}
                  >
                    Remove {appliedDiscountCode}
                  </button>
                ) : null}
              </div>

              <div className="space-y-2.5 border-t pt-4 text-sm">
              <div className="flex justify-between gap-4 text-muted-foreground">
                <span>Subtotal</span>
                  <span className="tabular-nums text-foreground">{formatCheckoutInr(quote?.subtotalAmount ?? totalEstimatedRent)}</span>
              </div>
              {(quote?.discountAmount ?? 0) > 0 ? (
                <div className="flex justify-between gap-4 text-emerald-700 dark:text-emerald-400">
                  <span>Discount{quote?.discountCode ? ` (${quote.discountCode})` : ""}</span>
                  <span className="tabular-nums">−{formatCheckoutInr(quote?.discountAmount ?? 0)}</span>
                </div>
              ) : null}
              <div className="flex justify-between gap-4 text-muted-foreground">
                <span>Deposit</span>
                  <span className="tabular-nums text-foreground">{formatCheckoutInr(quote?.depositAmount ?? totalDeposit)}</span>
              </div>
              {expressFee > 0 ? (
                <div className="flex justify-between gap-4 text-muted-foreground">
                  <span>Express delivery</span>
                  <span className="tabular-nums text-foreground">{formatCheckoutInr(expressFee)}</span>
                </div>
              ) : null}
                {distanceFee > 0 ? (
                  <div className="flex justify-between gap-4 text-muted-foreground">
                    <span>Distance delivery fee</span>
                    <span className="tabular-nums text-foreground">{formatCheckoutInr(distanceFee)}</span>
                  </div>
                ) : null}
              {/* Service fee UI hidden — keep for future re-enable */}
              {false && (
                <div className="flex justify-between gap-4 text-muted-foreground">
                  <span>Service fee</span>
                  <span className="tabular-nums text-foreground">{formatCheckoutInr(serviceFee)}</span>
                </div>
              )}
              {gstSummary ? (
                <div className="space-y-1">
                  <div className="flex justify-between gap-4 text-muted-foreground">
                    <span>{gstSummary.label}</span>
                    <span className="tabular-nums text-foreground">{formatCheckoutInr(gstSummary.amount)}</span>
                  </div>
                  {gstSummary.breakup.map((line) => (
                    <div key={line.key} className="flex justify-between gap-4 pl-3 text-xs text-muted-foreground">
                      <span>{line.label}</span>
                      <span className="tabular-nums">{formatCheckoutInr(line.amount)}</span>
                    </div>
                  ))}
                </div>
              ) : null}
              <div className="flex justify-between gap-4 border-t pt-3 text-base font-bold">
                <span>Total</span>
                <span className="tabular-nums">{formatCheckoutInr(grandTotal)}</span>
              </div>
                {quoteLoading && (
                  <p className="text-xs text-muted-foreground">Updating distance-based charges…</p>
                )}
                {quote?.buySuggestions?.length ? (
                  <div className="rounded-lg border border-amber-300 bg-amber-50 p-2.5 text-xs text-amber-900 dark:border-amber-500/40 dark:bg-amber-500/10 dark:text-amber-200">
                    {quote.buySuggestions.map((s) => (
                      <p key={s.listingId} className="leading-relaxed">
                        <span className="font-medium">{s.listingTitle}:</span> Rent {formatCheckoutInr(s.rentAmount)} meets or
                        exceeds Buy {formatCheckoutInr(s.buyAmount)} — switched to Buy.
                      </p>
                    ))}
                  </div>
                ) : null}
            </div>

            <div className="space-y-3 rounded-lg border border-border/70 bg-muted/20 p-3">
              <LegalAgreeCheckbox
                surface="customer_web"
                screen="checkout"
                agreed={acceptedLegal}
                onAgreedChange={setAcceptedLegal}
                prefix="I agree to the"
                id="checkout-legal-agree"
              />
              {sharingHealthData ? (
                <LegalAgreeCheckbox
                  surface="customer_web"
                  screen="prescription"
                  agreed={prescriptionConsentAgreed}
                  onAgreedChange={setAcceptedPrescriptionLegal}
                  disabled={prescriptionConsentLocked}
                  prefix="I consent to the"
                  id="checkout-privacy-health"
                />
              ) : null}
            </div>

            {quote?.ablePayTestMode ? (
              <div className="rounded-lg border border-amber-300 bg-amber-50 p-3 text-xs leading-relaxed text-amber-950 dark:border-amber-500/40 dark:bg-amber-500/10 dark:text-amber-100">
                <p className="font-semibold">Test payment. No real money is charged.</p>
                <p className="mt-1">
                  On the payment page choose Netbanking, then Demo Netbanking, then Success.
                </p>
              </div>
            ) : quote?.razorpayTestMode ? (
              <div className="rounded-lg border border-amber-300 bg-amber-50 p-3 text-xs leading-relaxed text-amber-950 dark:border-amber-500/40 dark:bg-amber-500/10 dark:text-amber-100">
                <p className="font-semibold">Test payment. No real money is charged.</p>
                <p className="mt-1">
                  Use card <span className="font-semibold">4100 2800 0000 1007</span>. Any future expiry, any CVV, and any name.
                  If a bank page opens, choose Success.
                </p>
              </div>
            ) : null}

            <Button
              className="w-full bg-gradient-primary font-semibold text-primary-foreground shadow-glow hover:opacity-95"
              size="lg"
              disabled={
                placeMutation.isPending
                || !!quoteError
                || quoteLoading
                || (!!appliedDiscountCode && !!quote?.discountMessage)
                || !acceptedLegal
                || (sharingHealthData && !prescriptionConsentAgreed)
              }
              onClick={() => {
                placeMutation.mutate();
              }}
            >
              {placeMutation.isPending ? (
                <>
                  <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                  Processing payment…
                </>
              ) : (
                `Pay ₹${grandTotal.toFixed(0)}`
              )}
            </Button>
            <p className="text-center text-xs text-muted-foreground">
              {quote?.ablePayTestMode
                ? "Secure payment. Orders are sent to vendors after payment succeeds."
                : "Secure payment via Razorpay. Orders are sent to vendors after payment succeeds."}
            </p>
          </CardContent>
        </Card>
      </div>

      <RentExceedsBuyDialog
        open={rentToBuyOpen}
        onOpenChange={setRentToBuyOpen}
        itemTitle={rentToBuySuggestion?.listingTitle}
        rentalTotal={rentToBuySuggestion?.rentAmount ?? 0}
        buyTotal={rentToBuySuggestion?.buyAmount ?? 0}
        durationLabel={(() => {
          const line = lines.find((l) => l.listingId === rentToBuySuggestion?.listingId);
          if (!line) return "this rental";
          if (line.rentalDurationLabel) return line.rentalDurationLabel;
          return formatRentalDuration(line.rentalDays, line.rentalPeriodUnit);
        })()}
        buyAvailable={
          lines.some(
            (l) =>
              l.listingId === rentToBuySuggestion?.listingId &&
              l.isBuyEnabled !== false &&
              (l.buyPrice ?? 0) > 0,
          )
        }
        compulsory
        onConfirmBuy={() => {
          const switchable = (l: (typeof lines)[number]) =>
            l.orderType === "rent" && l.isBuyEnabled !== false;
          for (const s of quote?.buySuggestions ?? []) {
            const line = lines.find((l) => l.listingId === s.listingId && switchable(l));
            if (line) updateLine(line.listingId, { orderType: "buy" });
          }
          if (rentToBuySuggestion) {
            const line = lines.find(
              (l) => l.listingId === rentToBuySuggestion.listingId && switchable(l),
            );
            if (line) updateLine(line.listingId, { orderType: "buy" });
          }
          setRentToBuySuggestion(null);
          toast.success("Order type updated to Buy");
        }}
      />
    </div>
  );
};

export default CustomerCheckout;
