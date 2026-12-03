import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { keepPreviousData, useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { ChevronRight } from "lucide-react";
import { customerApi, type CustomerOrderApi } from "@/app/services/customerApi";
import { Button } from "@/app/components/ui/button";
import { PageContentGate } from "@/app/components/shared/PageLoader";
import { TablePagination } from "@/app/components/shared/TablePagination";
import { ListingThumb } from "@/app/components/shared/ListingThumb";
import { toast } from "sonner";
import { useAuth } from "@/app/guards/AuthContext";
import { openHostedPaymentPage, openRazorpayCheckout } from "@/app/helpers/razorpayCheckout";
import { formatCustomerOrderStatusTitle, formatCustomerOrderStatusLabel, formatOrderTypeLabel, orderStatusBadgeSizeClass } from "@/app/helpers/orderStatus";
import { cn, resolveItemImageUrl } from "@/app/helpers/utils";
import { customerRefundChip } from "@/app/helpers/orderReturn";
import { cancelInfoChip, cancelInfoChipClass, customerCancellationChip } from "@/app/helpers/orderCancellation";
import { Badge } from "@/app/components/ui/badge";
import { CancelOrderConfirm } from "@/app/components/legal/CancelOrderConfirm";
import {
  ActiveFilterChips,
  FilterPanel,
  FilterSearchBar,
  FilterSection,
  FilterSelectRow,
  type ActiveFilterChip,
} from "@/app/components/shared/ProfessionalFilters";
import {
  inferPreset,
  isPlacedRangeOrdered,
  placedFilterLabel,
  placedLocalToUtcIso,
  PlacedRangeEditor,
  type PlacedPresetId,
} from "@/app/components/shared/PlacedRangeFilter";

const PAGE_SIZE = 8;

const STATUS_FILTERS = [
  "All",
  "Pending",
  "Confirmed",
  "In transit",
  "Active",
  "Returned",
  "Cancelled",
  "Bought Out",
] as const;

type StatusFilter = (typeof STATUS_FILTERS)[number];

function formatOrderDate(value?: string | null): string {
  if (!value?.trim()) return "";
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return value.trim();
  return d.toLocaleDateString(undefined, { year: "numeric", month: "short", day: "numeric" });
}

function compactDurationLabel(label?: string | null): string {
  if (!label?.trim()) return "";
  return label
    .replace(/\s*Billing Cycles?/gi, " cycles")
    .replace(/\s*Billing Cycle/gi, " cycle")
    .trim();
}

/** Single-line meta pills. Same height as status badges so a long label never stacks inside the chip. */
const orderMetaChipClass =
  "inline-flex h-5 shrink-0 items-center whitespace-nowrap rounded-full px-2 text-[10px] font-bold leading-none";

function formatDateRange(start?: string | null, end?: string | null): string {
  const a = formatOrderDate(start);
  const b = formatOrderDate(end);
  if (a && b) return `${a} → ${b}`;
  if (a) return a;
  if (b) return b;
  return "—";
}

function orderStatusBadgeClass(status: string): string {
  const s = status.toLowerCase().replace(/_/g, " ");
  if (s === "pending" || s === "awaiting vendor acceptance" || s === "pending vendor acceptance") {
    return "bg-amber-100 text-amber-900 dark:bg-amber-950/40 dark:text-amber-200";
  }
  if (s === "confirmed") {
    return "bg-sky-100 text-sky-900 dark:bg-sky-950/40 dark:text-sky-200";
  }
  if (s.includes("transit")) {
    return "bg-violet-100 text-violet-900 dark:bg-violet-950/40 dark:text-violet-200";
  }
  if (s === "active") {
    return "bg-emerald-100 text-emerald-900 dark:bg-emerald-950/40 dark:text-emerald-200";
  }
  if (s === "returned") {
    return "bg-slate-100 text-slate-800 dark:bg-slate-800/60 dark:text-slate-200";
  }
  if (s === "cancelled" || s === "canceled") {
    return "bg-muted text-muted-foreground";
  }
  if (s.includes("dispatch failed")) {
    return "bg-destructive/15 text-destructive dark:bg-destructive/20 dark:text-destructive";
  }
  if (s === "bought out") {
    return "bg-gradient-to-r from-fuchsia-500 to-purple-600 text-white font-medium shadow-sm border-0 dark:from-fuchsia-600 dark:to-purple-700";
  }
  return "bg-muted text-foreground";
}

function orderTypeBadgeClass(orderType: string): string {
  const t = orderType.toLowerCase().trim();
  if (t === "buy") {
    return "bg-indigo-50 text-indigo-700 border-indigo-200 dark:bg-indigo-950/40 dark:text-indigo-300 dark:border-indigo-900";
  }
  return "bg-teal-50 text-teal-700 border-teal-200 dark:bg-teal-950/40 dark:text-teal-300 dark:border-teal-900";
}

function isCustomerOrderCancellable(status: string): boolean {
  const s = status.trim().toLowerCase().replace(/_/g, " ");
  return s === "pending" || s === "awaiting vendor acceptance" || s === "awaiting payment";
}

/** Unpaid checkout draft: the customer left the payment window. Expires automatically after ~30 min. */
function isAwaitingPayment(status: string): boolean {
  return status.trim().toLowerCase().replace(/_/g, " ") === "awaiting payment";
}

const CustomerOrders = () => {
  const queryClient = useQueryClient();
  const { user } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const paymentNoticeShown = useRef(false);
  useEffect(() => {
    const payment = searchParams.get("payment");
    if (payment !== "success" && payment !== "failed") return;
    if (!paymentNoticeShown.current) {
      paymentNoticeShown.current = true;
      if (payment === "success") toast.success("Payment successful. Your order was sent to vendors.");
      else toast.error("Payment was not completed. You can pay again from this list.");
    }
    const next = new URLSearchParams(searchParams);
    next.delete("payment");
    setSearchParams(next, { replace: true });
  }, [searchParams, setSearchParams]);
  const initialStatus = searchParams.get("status") as StatusFilter;
  
  const [searchInput, setSearchInput] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [appliedFilter, setAppliedFilter] = useState<StatusFilter>(
    initialStatus && STATUS_FILTERS.includes(initialStatus) ? initialStatus : "All"
  );
  const [cancelOrderId, setCancelOrderId] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [draftFilter, setDraftFilter] = useState<StatusFilter>("All");
  const [placedFrom, setPlacedFrom] = useState("");
  const [placedTo, setPlacedTo] = useState("");
  const [draftPreset, setDraftPreset] = useState<PlacedPresetId>("any");
  const [draftFrom, setDraftFrom] = useState("");
  const [draftTo, setDraftTo] = useState("");

  useEffect(() => {
    const s = searchParams.get("status") as StatusFilter;
    if (s && STATUS_FILTERS.includes(s)) {
      setAppliedFilter(s);
    } else if (!s) {
      setAppliedFilter("All");
    }
  }, [searchParams]);

  const handleFilterChange = (label: StatusFilter) => {
    setAppliedFilter(label);
    if (label === "All") {
      searchParams.delete("status");
    } else {
      searchParams.set("status", label);
    }
    setSearchParams(searchParams, { replace: true });
  };

  const openFilters = () => {
    setDraftFilter(appliedFilter);
    setDraftFrom(placedFrom);
    setDraftTo(placedTo);
    setDraftPreset(inferPreset(placedFrom, placedTo));
    setFiltersOpen(true);
  };

  useEffect(() => {
    const t = window.setTimeout(() => setDebouncedSearch(searchInput.trim()), 350);
    return () => window.clearTimeout(t);
  }, [searchInput]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch, appliedFilter, placedFrom, placedTo]);

  const { data, isLoading, isPlaceholderData, error } = useQuery({
    queryKey: ["customer-order-summaries", page, debouncedSearch, appliedFilter, placedFrom, placedTo],
    queryFn: () =>
      customerApi.getOrderSummaries({
        search: debouncedSearch,
        status: appliedFilter,
        from: placedLocalToUtcIso(placedFrom),
        to: placedLocalToUtcIso(placedTo),
        page,
        pageSize: PAGE_SIZE,
      }, { quiet: true }),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
  });
  const isPageChanging = isPlaceholderData && !isLoading;

  const cancelMut = useMutation({
    mutationFn: (id: string) => customerApi.cancelOrder(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["customer-order-summaries"] });
      queryClient.invalidateQueries({ queryKey: ["customer-orders"] });
      toast.success("Order cancelled.");
    },
    onError: (err: Error) => toast.error(err.message),
  });

  const payMut = useMutation({
    mutationFn: async (orderId: string) => {
      const checkout = await customerApi.resumeCheckout(orderId);
      if (checkout.paymentLinkUrl && !checkout.razorpayOrderId) {
        await openHostedPaymentPage(checkout.paymentLinkUrl);
        return;
      }
      if (!checkout.razorpayOrderId) throw new Error("Payment is no longer available. Please place the order again.");
      const payment = await openRazorpayCheckout({
        key: checkout.razorpayKeyId,
        amountPaise: Math.round(Number(checkout.amount) * 100),
        currency: checkout.currency || "INR",
        orderId: checkout.razorpayOrderId,
        description: `Pay for ${checkout.orders.length} order(s)`,
        prefill: { name: user?.name || undefined, email: user?.email || undefined },
      });
      return customerApi.verifyCheckout({
        checkoutSessionId: checkout.checkoutSessionId,
        razorpayOrderId: payment.razorpay_order_id,
        razorpayPaymentId: payment.razorpay_payment_id,
        razorpaySignature: payment.razorpay_signature,
      });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["customer-order-summaries"] });
      queryClient.invalidateQueries({ queryKey: ["customer-orders"] });
      toast.success("Payment successful. Your order was sent to vendors.");
    },
    onError: (err: Error) =>
      toast.error(
        err.message === "Payment cancelled."
          ? "Payment was not completed. You can try again from this list."
          : err.message,
      ),
  });

  const pageSlice = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;
  const statusCounts = data?.statusCounts ?? {};

  const statusOptions = STATUS_FILTERS.filter(
    (label) => label !== "Bought Out" || (statusCounts["Bought Out"] ?? 0) > 0,
  );

  const activeChips: ActiveFilterChip[] = [];
  if (placedFrom || placedTo) {
    activeChips.push({
      key: "placed",
      label: placedFilterLabel(placedFrom, placedTo),
      onClear: () => {
        setPlacedFrom("");
        setPlacedTo("");
      },
    });
  }
  if (appliedFilter !== "All") {
    activeChips.push({
      key: "status",
      label: `${appliedFilter} (${statusCounts[appliedFilter] ?? 0})`,
      onClear: () => handleFilterChange("All"),
    });
  }

  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const safePage = Math.min(page, totalPages);

  useEffect(() => {
    if (page > totalPages) setPage(totalPages);
  }, [page, totalPages]);

  if (error) {
    return <p className="text-sm text-destructive">{error instanceof Error ? error.message : "Failed to load orders."}</p>;
  }

  return (
    <div className="space-y-8">
      <div>
        <h1 className="text-2xl font-bold tracking-tight">Orders</h1>
        <p className="mt-1 text-sm text-muted-foreground">Track every rental from request through return.</p>
      </div>

      <div className="max-w-2xl space-y-3">
        <FilterSearchBar
          value={searchInput}
          onChange={setSearchInput}
          placeholder="Search by order ID, item, or supplier"
          mobilePlaceholder="Search orders"
          activeCount={activeChips.length}
          onOpenFilters={openFilters}
          aria-label="Search orders"
        />
        <ActiveFilterChips
          chips={activeChips}
          onClearAll={
            activeChips.length > 1
              ? () => {
                  handleFilterChange("All");
                  setPlacedFrom("");
                  setPlacedTo("");
                }
              : undefined
          }
        />
      </div>

      <FilterPanel
        open={filtersOpen}
        onOpenChange={setFiltersOpen}
        title="Filter orders"
        description="Pick when the order was placed, then a status."
        onReset={() => {
          setDraftFilter("All");
          setDraftPreset("any");
          setDraftFrom("");
          setDraftTo("");
        }}
        resetLabel="Clear"
        onApply={() => {
          if (!isPlacedRangeOrdered(draftFrom, draftTo)) return;
          setPlacedFrom(draftFrom);
          setPlacedTo(draftTo);
          handleFilterChange(draftFilter);
        }}
        applyDisabled={!isPlacedRangeOrdered(draftFrom, draftTo)}
        applyLabel={
          !isPlacedRangeOrdered(draftFrom, draftTo)
            ? "End time is too early"
            : draftFrom || draftTo
              ? "Show matching orders"
              : draftFilter === "All"
                ? "Show all orders"
                : `Show ${draftFilter.toLowerCase()}`
        }
      >
        <div className="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto overscroll-contain">
          <FilterSection title="Order placed" className="shrink-0">
            <PlacedRangeEditor
              preset={draftPreset}
              from={draftFrom}
              to={draftTo}
              onChange={(next) => {
                setDraftPreset(next.preset);
                setDraftFrom(next.from);
                setDraftTo(next.to);
              }}
            />
          </FilterSection>
          <FilterSection title="Status" className="shrink-0">
            {statusOptions.map((label, index) => (
              <FilterSelectRow
                key={label}
                label={label}
                count={statusCounts[label] ?? 0}
                selected={draftFilter === label}
                onClick={() => setDraftFilter(label)}
                showDivider={index > 0}
              />
            ))}
          </FilterSection>
        </div>
      </FilterPanel>

      <p className="text-xs text-muted-foreground">
        Status note: <span className="font-medium">Cancelled</span> includes requests you stopped
        and orders no supplier accepted.
      </p>

      <PageContentGate loading={isLoading && !data}>
        <>
          <div className={cn("transition-opacity duration-200", isPageChanging && "opacity-50")}>
          {pageSlice.length > 0 ? (
            <div className="space-y-6">
              {(() => {
                // Group the pageSlice items by their baseOrderNumber prefix
                const groups: Array<{
                  baseOrderNumber: string;
                  items: CustomerOrderApi[];
                  date: string;
                  totalAmount: number;
                  isCancellable: boolean;
                }> = [];

                pageSlice.forEach((o: CustomerOrderApi) => {
                  const baseNum = o.orderNumber.split('-').slice(0, 3).join('-');
                  let g = groups.find((x) => x.baseOrderNumber === baseNum);
                  if (!g) {
                    g = {
                      baseOrderNumber: baseNum,
                      items: [],
                      date: o.startDate || "",
                      totalAmount: 0,
                      isCancellable: false,
                    };
                    groups.push(g);
                  }
                  g.items.push(o);
                  g.totalAmount += o.totalAmount;
                  g.isCancellable = g.isCancellable || isCustomerOrderCancellable(o.status);
                });

                return groups.map((group) => (
                  <div key={group.baseOrderNumber} className="overflow-hidden rounded-xl border border-border/80 bg-card p-4 shadow-sm transition-all hover:border-border/100 sm:p-6">
                    {/* Group Header */}
                    <div className="mb-3 border-b border-border/60 pb-3 sm:mb-4 sm:flex sm:items-center sm:justify-between sm:pb-4">
                      <div className="min-w-0">
                        <div className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">Order Group</div>
                        <div className="mt-0.5 truncate text-base font-bold text-foreground">{group.baseOrderNumber}</div>
                      </div>
                      <div className="mt-2 flex items-center justify-between gap-3 text-xs sm:mt-0 sm:justify-end sm:gap-4 sm:text-sm">
                        <div>
                          <span className="text-muted-foreground">Placed On:</span>{" "}
                          <span className="font-semibold text-foreground">{formatOrderDate(group.date)}</span>
                        </div>
                        <div>
                          <span className="text-muted-foreground">Total Paid:</span>{" "}
                          <span className="font-semibold text-foreground">₹{group.totalAmount.toFixed(0)}</span>
                        </div>
                      </div>
                    </div>

                    {/* Group Items */}
                    <div className="space-y-3 sm:space-y-4">
                      {group.items.map((o) => {
                        const imageUrl = resolveItemImageUrl(o);
                        const durationText = compactDurationLabel(o.rentalDurationLabel);
                        return (
                        <div key={o.id} className="flex flex-col gap-3 rounded-xl border border-border/50 bg-card p-3 shadow-sm transition-all duration-300 hover:border-border hover:bg-accent/10 sm:flex-row sm:items-center sm:justify-between sm:gap-4 sm:p-4">
                          <div className="flex min-w-0 flex-1 items-center gap-3">
                            <ListingThumb src={imageUrl} size="lg" className="border border-border shadow-sm" />
                            <div className="min-w-0 flex-1">
                              <Link
                                to={`/customer/orders/${encodeURIComponent(o.id)}`}
                                className="block truncate text-sm font-semibold text-foreground no-underline transition-colors hover:text-[#052A72] hover:no-underline dark:hover:text-[#8BB4FF]"
                              >
                                {o.listingTitle}
                              </Link>
                              {o.orderType?.toLowerCase() === "buy" ? (
                                <p className="mt-1 truncate font-sans text-xs font-semibold">
                                  <span className="text-[#052A72] dark:text-[#8BB4FF]">{formatOrderDate(o.startDate)}</span>
                                  <span className="text-[#3FA40B]/50 dark:text-[#6BC73A]/50"> · </span>
                                  <span className="text-[#3FA40B] dark:text-[#6BC73A]">Qty {o.quantity}</span>
                                </p>
                              ) : (
                                <div className="mt-1 space-y-0.5 font-sans text-xs font-semibold">
                                  <p className="truncate text-[#052A72] dark:text-[#8BB4FF]">
                                    {formatDateRange(o.startDate, o.endDate)}
                                  </p>
                                  <p className="truncate text-[#3FA40B] dark:text-[#6BC73A]">
                                    {durationText ? `${durationText} · ` : null}
                                    Qty {o.quantity}
                                  </p>
                                </div>
                              )}
                            </div>
                          </div>

                          <div className="flex w-full min-w-0 flex-wrap items-center justify-between gap-x-2 gap-y-1.5 border-t border-border/20 pt-3 sm:w-auto sm:justify-end sm:gap-3 sm:border-none sm:pt-0">
                            <div className="flex max-w-full flex-wrap items-center gap-1.5">
                              <Badge className={cn("h-5 shrink-0 whitespace-nowrap px-2 py-0 text-[10px] font-semibold leading-none", orderTypeBadgeClass(o.orderType))} variant="outline">
                                {formatOrderTypeLabel(o.orderType)}
                              </Badge>
                              {o.isExtended && o.orderType?.toLowerCase() !== "buy" ? (
                                <span className={cn(orderMetaChipClass, "bg-amber-100 text-amber-800 dark:bg-amber-900/40 dark:text-amber-300")}>
                                  EXTENDED
                                </span>
                              ) : null}
                              {customerRefundChip(o.returnSettlement) ? (
                                <span className={cn(orderMetaChipClass, "bg-sky-100 text-sky-900 dark:bg-sky-950/50 dark:text-sky-200")}>
                                  {customerRefundChip(o.returnSettlement)}
                                </span>
                              ) : null}
                              {cancelInfoChip(o.cancelInfo) ? (
                                <span
                                  title={o.cancelInfo?.label}
                                  className={cn(orderMetaChipClass, cancelInfoChipClass(o.cancelInfo))}
                                >
                                  {cancelInfoChip(o.cancelInfo)}
                                </span>
                              ) : null}
                              {customerCancellationChip(o.cancellationRefund) ? (
                                <span className={cn(orderMetaChipClass, "bg-sky-100 text-sky-900 dark:bg-sky-950/50 dark:text-sky-200")}>
                                  {customerCancellationChip(o.cancellationRefund)}
                                </span>
                              ) : null}
                              <Badge
                                title={formatCustomerOrderStatusTitle(o.status)}
                                className={cn("shrink-0", orderStatusBadgeSizeClass, orderStatusBadgeClass(o.status))}
                                variant="outline"
                              >
                                {formatCustomerOrderStatusLabel(o.status)}
                              </Badge>
                            </div>
                            <div className="ml-auto flex shrink-0 flex-nowrap items-center gap-1 sm:ml-0 sm:gap-3">
                              <span className="text-xs font-semibold tabular-nums text-foreground sm:text-sm">₹{o.totalAmount.toFixed(0)}</span>
                              {isAwaitingPayment(o.status) ? (
                                <Button
                                  size="sm"
                                  className="h-7 shrink-0 px-2 text-xs font-semibold sm:h-8 sm:px-3"
                                  disabled={payMut.isPending}
                                  onClick={() => payMut.mutate(o.id)}
                                >
                                  {payMut.isPending && payMut.variables === o.id ? "Opening…" : "Pay now"}
                                </Button>
                              ) : null}
                              {isCustomerOrderCancellable(o.status) ? (
                                <Button
                                  variant="ghost"
                                  size="sm"
                                  className="h-7 shrink-0 px-1.5 text-xs font-semibold text-destructive hover:bg-destructive/10 hover:text-destructive sm:h-8 sm:px-2"
                                  disabled={cancelMut.isPending}
                                  onClick={() => setCancelOrderId(o.id)}
                                >
                                  Cancel
                                </Button>
                              ) : null}
                              <Button
                                size="sm"
                                variant="ghost"
                                asChild
                                className="group/btn flex h-7 shrink-0 items-center gap-0.5 px-1.5 text-xs font-semibold text-primary transition-colors hover:bg-accent sm:h-8 sm:gap-1 sm:px-2"
                              >
                                <Link to={`/customer/orders/${encodeURIComponent(o.id)}`}>
                                  Details
                                  <ChevronRight className="h-3.5 w-3.5 transition-transform group-hover/btn:translate-x-0.5" />
                                </Link>
                              </Button>
                            </div>
                          </div>
                        </div>
                      );
                      })}
                    </div>
                  </div>
                ));
              })()}
            </div>
          ) : null}

          {pageSlice.length === 0 && (
            <p className="text-sm text-muted-foreground">
              {totalCount === 0 && appliedFilter === "All" && !debouncedSearch ? (
                <>
                  No orders yet.{" "}
                  <Link to="/customer/shop" className="font-medium text-primary hover:underline">
                    Continue shopping
                  </Link>
                </>
              ) : (
                "No orders match your search or filter."
              )}
            </p>
          )}

          <TablePagination
            page={safePage}
            pageSize={PAGE_SIZE}
            total={totalCount}
            onPageChange={setPage}
            label="orders"
          />
          </div>
        </>
      </PageContentGate>
      <CancelOrderConfirm
        open={!!cancelOrderId}
        onOpenChange={(open) => {
          if (!open) setCancelOrderId(null);
        }}
        pending={cancelMut.isPending}
        onConfirm={() => {
          if (!cancelOrderId) return;
          cancelMut.mutate(cancelOrderId, { onSettled: () => setCancelOrderId(null) });
        }}
      />
    </div>
  );
};

export default CustomerOrders;
