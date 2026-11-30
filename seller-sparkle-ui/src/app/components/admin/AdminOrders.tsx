import { useEffect, useMemo, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { adminApi, type AdminOrderDto } from "@/app/services/adminApi";
import { useSearchParams, useNavigate, useLocation } from "react-router-dom";
import { PageHeader } from "@/app/components/shared/PageHeader";
import { Card, CardContent } from "@/app/components/ui/card";
import { Button } from "@/app/components/ui/button";
import { Badge } from "@/app/components/ui/badge";
import { PageContentGate } from "@/app/components/shared/PageLoader";
import { TablePagination } from "@/app/components/shared/TablePagination";
import { ListingThumb } from "@/app/components/shared/ListingThumb";
import {
  RefreshCw,
  ShoppingBag,
  TrendingUp,
  RotateCcw,
  AlertCircle,
  Truck,
  Building,
  ChevronRight,
} from "lucide-react";
import { formatOrderStatusLabel, formatOrderStatusTitle, orderStatusBadgeSizeClass } from "@/app/helpers/orderStatus";
import { adminRefundChip } from "@/app/helpers/orderReturn";
import { adminCancellationChip, cancelInfoChip, cancelInfoChipClass } from "@/app/helpers/orderCancellation";
import { cn, resolveItemImageUrl } from "@/app/helpers/utils";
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

const statusTabs = [
  { id: "all", label: "All" },
  { id: "pending", label: "Pending" },
  { id: "confirmed", label: "Confirmed" },
  { id: "in_transit", label: "In Transit" },
  { id: "active", label: "Active" },
  { id: "returned", label: "Returned" },
  { id: "bought_out", label: "Bought Out" },
  { id: "cancelled", label: "Cancelled" },
  { id: "dispatch_failed", label: "Dispatch Failed" },
  { id: "awaiting_payment", label: "Awaiting Payment" },
] as const;

function orderStatusBadgeClass(status: string): string {
  const s = status.toLowerCase().replace(/_/g, " ");
  if (s === "pending" || s.includes("awaiting")) {
    return "bg-amber-100 text-amber-900 dark:bg-amber-950/40 dark:text-amber-200";
  }
  if (s === "confirmed") {
    return "bg-sky-100 text-sky-900 dark:bg-sky-950/40 dark:text-sky-200";
  }
  if (s.includes("transit")) {
    return "bg-violet-100 text-violet-900 dark:bg-violet-950/40 dark:text-violet-200";
  }
  if (s === "active") {
    return "bg-emerald-600 text-white dark:bg-emerald-600 dark:text-white";
  }
  if (s === "returned") {
    return "bg-slate-100 text-slate-800 dark:bg-slate-800/60 dark:text-slate-200";
  }
  if (s === "cancelled" || s === "canceled") {
    return "bg-muted text-muted-foreground";
  }
  if (s.includes("dispatch failed")) {
    return "bg-destructive/10 text-destructive border-destructive/20 dark:bg-destructive/20 dark:text-destructive dark:border-destructive/80";
  }
  if (s === "bought out") {
    return "bg-fuchsia-100 text-fuchsia-800 border-fuchsia-200 dark:bg-fuchsia-900/40 dark:text-fuchsia-300 dark:border-fuchsia-800/50";
  }
  return "bg-muted text-foreground border-border";
}

function orderTypeBadgeClass(orderType: string): string {
  const t = orderType.toLowerCase().trim();
  if (t === "buy") {
    return "bg-indigo-50 text-indigo-700 border-indigo-200 dark:bg-indigo-950/40 dark:text-indigo-300 dark:border-indigo-900";
  }
  return "bg-teal-50 text-teal-700 border-teal-200 dark:bg-teal-950/40 dark:text-teal-300 dark:border-teal-900";
}

export const AdminOrders = () => {
  const [searchInput, setSearchInput] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams] = useSearchParams();
  const urlTab = searchParams.get("tab") as (typeof statusTabs)[number]["id"];
  const isValidTab = statusTabs.some(t => t.id === urlTab);
  
  const [activeTab, setActiveTab] = useState<(typeof statusTabs)[number]["id"]>(
    isValidTab ? urlTab : "all"
  );
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [draftTab, setDraftTab] = useState<(typeof statusTabs)[number]["id"]>("all");
  const [placedFrom, setPlacedFrom] = useState("");
  const [placedTo, setPlacedTo] = useState("");
  const [draftPreset, setDraftPreset] = useState<PlacedPresetId>("any");
  const [draftFrom, setDraftFrom] = useState("");
  const [draftTo, setDraftTo] = useState("");

  useEffect(() => {
    if (urlTab && isValidTab && urlTab !== activeTab) {
      setActiveTab(urlTab);
    }
  }, [urlTab]);
  const [page, setPage] = useState(1);

  const [manualRefresh, setManualRefresh] = useState(false);
  const { data, isLoading, refetch, isPlaceholderData } = useQuery({
    queryKey: ["admin-order-summaries", page, debouncedSearch, activeTab, placedFrom, placedTo],
    queryFn: () =>
      adminApi.getAdminOrderSummaries({
        search: debouncedSearch,
        status: activeTab,
        from: placedLocalToUtcIso(placedFrom),
        to: placedLocalToUtcIso(placedTo),
        page,
        pageSize: PAGE_SIZE,
      }, { quiet: true }),
    placeholderData: keepPreviousData,
  });
  const isPageChanging = isPlaceholderData && !isLoading;

  const orders = data?.items ?? [];
  const stats = data?.stats ?? { totalCount: 0, revenue: 0, active: 0, returned: 0, failed: 0 };
  const statusCounts = data?.statusCounts ?? {};
  const totalCount = data?.totalCount ?? 0;
  // Unpaid checkouts stay out of the normal list. When a search matches some, tell the admin
  // (the search response already counts them under "awaiting_payment") instead of showing "not found".
  const awaitingPaymentMatches =
    debouncedSearch && activeTab !== "awaiting_payment" && !isPlaceholderData
      ? (statusCounts["awaiting_payment"] ?? 0)
      : 0;

  useEffect(() => {
    const openParam = searchParams.get("open");
    const stateOpenOrderId = (location.state as { openOrderId?: string } | null)?.openOrderId;
    const targetOrderId = stateOpenOrderId || openParam;

    if (targetOrderId) {
      navigate(`/admin/orders/${encodeURIComponent(targetOrderId)}`, { replace: true });
    }
  }, [searchParams, location.state, navigate]);

  useEffect(() => {
    const t = window.setTimeout(() => setDebouncedSearch(searchInput.trim()), 350);
    return () => window.clearTimeout(t);
  }, [searchInput]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch, activeTab, placedFrom, placedTo]);

  const statusOptions = statusTabs.filter(
    (tab) => tab.id !== "bought_out" || (statusCounts[tab.id] ?? 0) > 0,
  );

  const activeTabLabel = statusTabs.find((t) => t.id === activeTab)?.label ?? "All";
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
  if (activeTab !== "all") {
    activeChips.push({
      key: "status",
      label: `${activeTabLabel} (${statusCounts[activeTab] ?? 0})`,
      onClear: () => setActiveTab("all"),
    });
  }

  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const safePage = Math.min(page, totalPages);

  useEffect(() => {
    if (page > totalPages) setPage(totalPages);
  }, [page, totalPages]);

  const groupedOrders = useMemo(() => {
    const groups: Array<{
      baseOrderNumber: string;
      items: AdminOrderDto[];
      date: string;
      customerName: string;
      customerEmail: string;
      totalAmount: number;
    }> = [];

    orders.forEach((order) => {
      const baseNum = order.orderNumber.split("-").slice(0, 3).join("-");
      let g = groups.find((x) => x.baseOrderNumber === baseNum);
      if (!g) {
        g = {
          baseOrderNumber: baseNum,
          items: [],
          date: order.createdOnUtc,
          customerName: order.customerName,
          customerEmail: order.customerEmail,
          totalAmount: 0,
        };
        groups.push(g);
      }
      g.items.push(order);
      g.totalAmount += order.totalAmount;
    });

    return groups;
  }, [orders]);

  return (
    <div className="space-y-6">
      <PageHeader
        title="Customer Orders Tracking"
        description="Comprehensive dashboard to check status transitions, split orders, and vendor fulfillment statistics."
        actions={
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              setManualRefresh(true);
              void refetch().finally(() => setManualRefresh(false));
            }}
            disabled={manualRefresh || isLoading}
          >
            <RefreshCw className={cn("mr-2 h-4 w-4", manualRefresh && "animate-spin")} />
            Refresh
          </Button>
        }
      />

      {/* Stats Cards */}
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
        <Card className="border-border/60 bg-card/60 backdrop-blur-md">
          <CardContent className="p-4 sm:p-5">
            <div className="flex items-center gap-3">
              <div className="rounded-lg bg-primary/10 p-2.5 text-primary">
                <ShoppingBag className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider leading-tight">Total Items Ordered</p>
                <h3 className="mt-1 text-lg sm:text-xl font-bold tracking-tight tabular-nums whitespace-nowrap">{stats.totalCount}</h3>
              </div>
            </div>
          </CardContent>
        </Card>

        <Card className="border-border/60 bg-card/60 backdrop-blur-md">
          <CardContent className="p-4 sm:p-5">
            <div className="flex items-center gap-3">
              <div className="rounded-lg bg-emerald-50 p-2.5 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300">
                <TrendingUp className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider leading-tight">Platform Revenue</p>
                <h3 className="mt-1 text-lg sm:text-xl font-bold tracking-tight tabular-nums whitespace-nowrap">₹{stats.revenue.toFixed(0)}</h3>
              </div>
            </div>
          </CardContent>
        </Card>

        <Card className="border-border/60 bg-card/60 backdrop-blur-md">
          <CardContent className="p-4 sm:p-5">
            <div className="flex items-center gap-3">
              <div className="rounded-lg bg-indigo-50 p-2.5 text-indigo-700 dark:bg-indigo-500/15 dark:text-indigo-300">
                <Truck className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider leading-tight">Active Rentals</p>
                <h3 className="mt-1 text-lg sm:text-xl font-bold tracking-tight tabular-nums whitespace-nowrap">{stats.active}</h3>
              </div>
            </div>
          </CardContent>
        </Card>

        <Card className="border-border/60 bg-card/60 backdrop-blur-md">
          <CardContent className="p-4 sm:p-5">
            <div className="flex items-center gap-3">
              <div className="rounded-lg bg-slate-500/10 text-slate-500 p-2.5">
                <RotateCcw className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider leading-tight">Completed Rentals</p>
                <h3 className="mt-1 text-lg sm:text-xl font-bold tracking-tight tabular-nums whitespace-nowrap">{stats.returned}</h3>
              </div>
            </div>
          </CardContent>
        </Card>

        <Card className="border-border/60 bg-card/60 backdrop-blur-md">
          <CardContent className="p-4 sm:p-5">
            <div className="flex items-center gap-3">
              <div className="rounded-lg bg-destructive/10 text-destructive p-2.5">
                <AlertCircle className="h-5 w-5" />
              </div>
              <div className="min-w-0 flex-1">
                <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider leading-tight">Dispatch Failed</p>
                <h3 className="mt-1 text-lg sm:text-xl font-bold tracking-tight text-destructive tabular-nums whitespace-nowrap">{stats.failed}</h3>
              </div>
            </div>
          </CardContent>
        </Card>
      </div>

      {/* Main Filter & List Container */}
      <Card className="border-border/60 p-4 sm:p-6 lg:p-8">
        <div className="mb-6 max-w-2xl space-y-3">
          <FilterSearchBar
            value={searchInput}
            onChange={setSearchInput}
            placeholder="Search by order prefix, item, customer, or vendor..."
            mobilePlaceholder="Search orders"
            activeCount={activeChips.length}
            onOpenFilters={() => {
              setDraftTab(activeTab);
              setDraftFrom(placedFrom);
              setDraftTo(placedTo);
              setDraftPreset(inferPreset(placedFrom, placedTo));
              setFiltersOpen(true);
            }}
            aria-label="Search orders"
          />
          <ActiveFilterChips
            chips={activeChips}
            onClearAll={
              activeChips.length > 1
                ? () => {
                    setActiveTab("all");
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
            setDraftTab("all");
            setDraftPreset("any");
            setDraftFrom("");
            setDraftTo("");
          }}
          resetLabel="Clear"
          onApply={() => {
            if (!isPlacedRangeOrdered(draftFrom, draftTo)) return;
            setPlacedFrom(draftFrom);
            setPlacedTo(draftTo);
            setActiveTab(draftTab);
          }}
          applyDisabled={!isPlacedRangeOrdered(draftFrom, draftTo)}
          applyLabel={
            !isPlacedRangeOrdered(draftFrom, draftTo)
              ? "End time is too early"
              : draftFrom || draftTo
                ? "Show matching orders"
                : draftTab === "all"
                  ? "Show all orders"
                  : `Show ${(statusTabs.find((t) => t.id === draftTab)?.label ?? draftTab).toLowerCase()}`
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
              {statusOptions.map((tab, index) => (
                <FilterSelectRow
                  key={tab.id}
                  label={tab.label}
                  count={statusCounts[tab.id] ?? 0}
                  selected={draftTab === tab.id}
                  onClick={() => setDraftTab(tab.id)}
                  showDivider={index > 0}
                />
              ))}
            </FilterSection>
          </div>
        </FilterPanel>

        {awaitingPaymentMatches > 0 && (
          <div
            role="status"
            className="mb-4 flex flex-col gap-2 rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900 sm:flex-row sm:items-center sm:justify-between dark:border-amber-900 dark:bg-amber-950/40 dark:text-amber-200"
          >
            <p>
              {awaitingPaymentMatches === 1
                ? "1 matching order is awaiting payment. It is not a confirmed order yet, so it is not in this list."
                : `${awaitingPaymentMatches} matching orders are awaiting payment. They are not confirmed orders yet, so they are not in this list.`}
            </p>
            <button
              type="button"
              onClick={() => setActiveTab("awaiting_payment")}
              className="shrink-0 self-start rounded-md border border-amber-300 bg-white px-3 py-1.5 text-xs font-semibold text-amber-900 hover:bg-amber-100 sm:self-auto dark:border-amber-800 dark:bg-transparent dark:text-amber-200 dark:hover:bg-amber-900/40"
            >
              View awaiting payment
            </button>
          </div>
        )}

        <PageContentGate loading={isLoading}>{groupedOrders.length === 0 ? (
          <p className="py-12 text-center text-sm text-muted-foreground">No customer orders found matching current criteria.</p>
        ) : (
          <div className={cn("space-y-4 transition-opacity duration-200", isPageChanging && "opacity-50")}>
            {groupedOrders.map((group) => (
              <div key={group.baseOrderNumber} className="min-w-0 overflow-hidden rounded-xl border border-border/80 bg-card p-4 shadow-sm transition-all hover:border-border/100 sm:p-6">
                {/* Transaction Group Header */}
                <div className="mb-4 flex flex-col gap-3 border-b border-border/60 pb-4 md:flex-row md:items-center md:justify-between">
                  <div className="min-w-0 space-y-0.5">
                    <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground">Order Group</span>
                    <h4 className="break-all text-base font-bold text-foreground">{group.baseOrderNumber}</h4>
                  </div>
                  <div className="grid grid-cols-1 gap-1 text-xs text-muted-foreground sm:grid-cols-2 sm:gap-x-6 sm:gap-y-2 md:flex md:gap-6">
                    <p className="truncate"><span className="font-semibold text-foreground">{group.customerName}</span></p>
                    <p className="truncate">{group.customerEmail}</p>
                    <p>{new Date(group.date).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })}</p>
                    <p>Total <span className="font-bold text-primary">₹{group.totalAmount.toFixed(0)}</span></p>
                  </div>
                </div>

                {/* Sub items within order group */}
                <div className="space-y-3">
                  {group.items.map((item) => {
                    const imageUrl = resolveItemImageUrl(item);
                    return (
                    <div key={item.orderId}
                      role="link"
                      tabIndex={0}
                      onClick={() => navigate(`/admin/orders/${encodeURIComponent(item.orderId)}`)}
                      onKeyDown={(event) => {
                        if (event.key === "Enter" || event.key === " ") {
                          event.preventDefault();
                          navigate(`/admin/orders/${encodeURIComponent(item.orderId)}`);
                        }
                      }}
                      className="flex min-w-0 cursor-pointer flex-col gap-3 rounded-xl border border-border/50 bg-card p-3 shadow-sm transition-all duration-300 hover:border-border hover:bg-accent/10 sm:flex-row sm:items-center sm:justify-between sm:p-4"
                    >
                      <div className="flex min-w-0 flex-1 items-center gap-3 sm:gap-4">
                        <ListingThumb src={imageUrl} size="lg" className="border border-border shadow-sm" />
                        <div className="min-w-0 flex-1">
                          <p className="truncate text-sm font-semibold text-foreground">{item.listingTitle}</p>
                          <p className="mt-1 flex min-w-0 flex-wrap items-center gap-x-2 gap-y-0.5 text-xs text-muted-foreground">
                            <span className="inline-flex min-w-0 items-center gap-1">
                              <Building className="h-3.5 w-3.5 shrink-0 opacity-60" />
                              <span className="truncate">{item.vendorName}</span>
                            </span>
                            <span>Qty {item.quantity}</span>
                            <span>{item.orderType === "rent" ? `${item.rentalDays} days` : "Buy"}</span>
                          </p>
                        </div>
                      </div>

                      <div className="flex w-full min-w-0 items-center justify-between gap-2 border-t border-border/40 pt-2.5 sm:w-auto sm:justify-end sm:gap-3 sm:border-none sm:pt-0">
                        <div className="flex min-w-0 flex-1 flex-wrap items-center gap-1.5">
                          <Badge
                            title={formatOrderStatusTitle(item.status)}
                            className={cn("shrink-0", orderStatusBadgeSizeClass, orderStatusBadgeClass(item.status))}
                            variant="outline"
                          >
                            {formatOrderStatusLabel(item.status)}
                          </Badge>
                          <Badge className={cn("h-5 shrink-0 whitespace-nowrap px-2 py-0 text-[10px] font-semibold leading-none", orderTypeBadgeClass(item.orderType))} variant="outline">
                            {item.orderType.toUpperCase()}
                          </Badge>
                          {item.isExtended ? (
                            <Badge className="h-5 shrink-0 whitespace-nowrap border-amber-200 bg-amber-100 px-2 py-0 text-[10px] font-bold leading-none text-amber-800 dark:border-amber-800/50 dark:bg-amber-900/40 dark:text-amber-300" variant="outline">
                              EXTENDED
                            </Badge>
                          ) : null}
                          {adminRefundChip(item.returnSettlement) ? (
                            <span className="shrink-0 whitespace-nowrap rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-bold leading-none text-sky-900 dark:bg-sky-950/50 dark:text-sky-200">
                              {adminRefundChip(item.returnSettlement)}
                            </span>
                          ) : null}
                          {cancelInfoChip(item.cancelInfo) ? (
                            <span
                              title={item.cancelInfo?.label}
                              className={cn("shrink-0 whitespace-nowrap rounded px-1.5 py-0.5 text-[10px] font-bold leading-none", cancelInfoChipClass(item.cancelInfo))}
                            >
                              {cancelInfoChip(item.cancelInfo)}
                            </span>
                          ) : null}
                          {adminCancellationChip(item.cancellationRefund) ? (
                            <span className="shrink-0 whitespace-nowrap rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-bold leading-none text-sky-900 dark:bg-sky-950/50 dark:text-sky-200">
                              {adminCancellationChip(item.cancellationRefund)}
                            </span>
                          ) : null}
                        </div>
                        <div className="flex shrink-0 items-center gap-0.5">
                          <span className="text-xs font-semibold tabular-nums text-foreground sm:text-sm">₹{item.totalAmount.toFixed(0)}</span>
                          <span className="inline-flex h-8 shrink-0 items-center px-1 text-xs font-semibold text-primary">
                            <span className="sm:hidden">Details</span>
                            <span className="hidden sm:inline">View details</span>
                            <ChevronRight className="h-3.5 w-3.5" />
                          </span>
                        </div>
                      </div>
                    </div>
                  );
                  })}
                </div>
              </div>
            ))}

            <TablePagination
              page={safePage}
              pageSize={PAGE_SIZE}
              total={totalCount}
              onPageChange={setPage}
              label="order items"
            />
          </div>
        )}</PageContentGate>
      </Card>
    </div>
  );
};

export default AdminOrders;
