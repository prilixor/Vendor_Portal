import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { Check, Barcode, CheckCircle2, ImageOff, ImagePlus, Images, Info, Loader2, Pencil, Plus, X } from "lucide-react";
import { formatGstRateLabel } from "@/app/helpers/gstLabel";
import { mediaObjectKey, useStableMediaUrls } from "@/app/helpers/stableMediaUrl";
import type { OrderCancelInfoApi } from "@/app/helpers/orderCancellation";
import { formatOrderStatusLabel, formatOrderStatusTitle, formatOrderTypeLabel, orderShowsVendorPayout, orderStatusBadgeSizeClass } from "@/app/helpers/orderStatus";
import { cn, orderPhotoTileUrl, originalUrlFromThumb, photoAtSlot, resolveItemImageUrl, retryOriginalOnImageError } from "@/app/helpers/utils";
import { Card, CardContent, CardHeader } from "@/app/components/ui/card";
import { TakePhotoButton } from "@/app/components/shared/TakePhotoButton";
import { Button } from "@/app/components/ui/button";
import { Badge } from "@/app/components/ui/badge";
import { PageLoaderSlot } from "@/app/components/shared/PageLoader";
import { ZoomableImageStage } from "@/app/components/shared/ZoomableImageStage";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/app/components/ui/dialog";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/app/components/ui/alert-dialog";
import { Label } from "@/app/components/ui/label";
import { Input } from "@/app/components/ui/input";
import { Textarea } from "@/app/components/ui/textarea";
import { useAuth } from "@/app/guards/AuthContext";
import {
  vendorOnboardingApi,
  type VendorOrderApiDto,
  type VendorOrderImageApiDto,
  type VendorOrderImageRequestApiDto,
  type VendorProductAssetApiDto,
  type OrderContinuationsDto,
  type PendingExtensionDto,
  extensionVendorPayout,
} from "@/app/services/vendorOnboardingApi";
import { formatInr, vendorClaimLabel } from "@/app/helpers/orderReturn";
import { toast } from "sonner";
import { BackLink } from "@/app/components/shared/BackLink";
import { VendorOrderEmergencyCard } from "@/app/components/vendor/VendorOrderEmergencyCard";
import { OrderPrescriptionFilesCard } from "@/app/components/shared/OrderPrescriptionFilesCard";
import type { CustomerPrescriptionFileApi } from "@/app/services/customerApi";

const filterAssetsForOrder = (
  assets: VendorProductAssetApiDto[],
  listingId: string,
  productVariantId?: string,
) =>
  assets.filter((asset) => {
    if (asset.vendorProductListingId !== listingId) return false;
    if (asset.status.trim().toLowerCase() !== "available") return false;
    if (productVariantId && asset.productVariantId && asset.productVariantId !== productVariantId) {
      return false;
    }
    return true;
  });

const normalizeAssetTag = (tag: string) => tag.trim().toLowerCase();

const getUsedAssetTags = (tags: string[], excludeIndex: number) =>
  new Set(
    tags
      .map((tag, index) => (index === excludeIndex ? "" : tag))
      .map(normalizeAssetTag)
      .filter(Boolean),
  );

const filterAvailableAssets = (
  assets: VendorProductAssetApiDto[],
  usedTags: Set<string>,
  query: string,
) => {
  const q = query.trim().toLowerCase();
  return assets.filter((asset) => {
    const tag = normalizeAssetTag(asset.assetTag);
    if (usedTags.has(tag)) return false;
    if (q && !tag.includes(q)) return false;
    return true;
  });
};

const countRemainingAssets = (assets: VendorProductAssetApiDto[], tags: string[]) => {
  const used = new Set(tags.map(normalizeAssetTag).filter(Boolean));
  return assets.filter((asset) => !used.has(normalizeAssetTag(asset.assetTag))).length;
};

const hasDuplicateAssetTags = (tags: string[]) => {
  const seen = new Set<string>();
  for (const tag of tags) {
    const normalized = normalizeAssetTag(tag);
    if (!normalized) continue;
    if (seen.has(normalized)) return true;
    seen.add(normalized);
  }
  return false;
};

const canAssignOrderSerials = (status?: string) => {
  const compact = (status ?? "").trim().toLowerCase().replace(/\s+/g, "_");
  return compact === "confirmed" || compact === "in_transit" || compact === "active";
};

const AssignedSerialNumbersCard = ({
  tags,
  onAdd,
  adding,
}: {
  tags: string[];
  onAdd?: () => void;
  adding?: boolean;
}) => {
  const assigned = tags.map((tag) => tag.trim()).filter(Boolean);

  return (
    <Card className="border-border/80 shadow-sm overflow-hidden">
      <CardHeader className="pb-3">
        <div className="flex items-start justify-between gap-3">
          <div className="flex items-start gap-3">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
              <Barcode className="h-5 w-5" />
            </div>
            <div>
              <p className="text-lg font-semibold leading-tight">Assigned serial numbers</p>
              <p className="text-xs text-muted-foreground mt-1">
                Linked to this line item for dispatch and inventory tracking.
              </p>
            </div>
          </div>
          {assigned.length > 0 ? (
            <Badge variant="secondary" className="shrink-0 font-normal tabular-nums">
              {assigned.length} {assigned.length === 1 ? "unit" : "units"}
            </Badge>
          ) : null}
        </div>
      </CardHeader>
      <CardContent className="pt-0">
        {assigned.length > 0 ? (
          <div className="grid gap-2 sm:grid-cols-2">
            {assigned.map((tag, idx) => (
              <div
                key={`${tag}-${idx}`}
                className="flex items-center gap-3 rounded-xl border border-border/60 bg-muted/30 px-3 py-2.5 transition-colors hover:bg-muted/50"
              >
                <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border border-border/50 bg-background text-xs font-semibold text-muted-foreground">
                  {idx + 1}
                </div>
                <div className="min-w-0 flex-1">
                  <p className="text-[10px] font-medium uppercase tracking-wide text-muted-foreground">Serial</p>
                  <p className="font-mono text-sm font-semibold truncate" title={tag}>
                    {tag}
                  </p>
                </div>
                <CheckCircle2 className="h-4 w-4 shrink-0 text-emerald-600 dark:text-emerald-400" aria-hidden />
              </div>
            ))}
          </div>
        ) : (
          <div className="flex flex-col gap-3 rounded-xl border border-dashed border-border/80 bg-muted/20 px-3 py-4 sm:flex-row sm:items-center sm:justify-between">
            <p className="text-sm text-muted-foreground">
              No serial number on this item yet. Add it here if it was skipped at dispatch.
            </p>
            {onAdd ? (
              <Button type="button" variant="outline" className="shrink-0" disabled={adding} onClick={onAdd}>
                <Plus className="mr-1.5 h-4 w-4" />
                Add serial numbers
              </Button>
            ) : null}
          </div>
        )}
      </CardContent>
    </Card>
  );
};

const AssignedSerialNumbersList = ({ tags }: { tags: string[] }) => {
  const assigned = tags.map((tag) => tag.trim()).filter(Boolean);
  if (assigned.length === 0) return null;

  return (
    <div className="grid gap-2">
      {assigned.map((tag, idx) => (
        <div
          key={`${tag}-${idx}`}
          className="flex items-center gap-3 rounded-xl border border-border/60 bg-muted/30 px-3 py-2.5"
        >
          <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border border-border/50 bg-background text-xs font-semibold text-muted-foreground">
            {idx + 1}
          </div>
          <div className="min-w-0 flex-1">
            <p className="text-[10px] font-medium uppercase tracking-wide text-muted-foreground">Item {idx + 1}</p>
            <p className="font-mono text-sm font-semibold truncate">{tag}</p>
          </div>
          <CheckCircle2 className="h-4 w-4 shrink-0 text-emerald-600 dark:text-emerald-400" aria-hidden />
        </div>
      ))}
    </div>
  );
};

const getTimelineSteps = (orderType?: string, status?: string) => {
  const isBuy = orderType?.toLowerCase() === "buy";
  if (isBuy) {
    return [
      { key: "placed", label: "Order Placed" },
      { key: "confirmed", label: "Vendor Confirmed" },
      { key: "out", label: "Out for Delivery" },
      { key: "active", label: "Delivered & Purchased" },
    ];
  }
  const steps = [
    { key: "placed", label: "Order Placed" },
    { key: "confirmed", label: "Vendor Confirmed" },
    { key: "out", label: "Out for Delivery" },
    { key: "delivered", label: "Delivered" },
    { key: "active", label: "Rental Active" },
    { key: "returned", label: "Returned" },
  ];
  // Customers can no longer request a buyout. Keep the stage only for an order that was already bought out.
  if (status?.trim().toLowerCase().replace(/\s+/g, "_") === "bought_out") {
    steps.push({ key: "bought_out", label: "Bought Out" });
  }
  return steps;
};

function formatDetailDate(value?: string): string {
  if (!value?.trim()) return "—";
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return value;
  return d.toLocaleDateString(undefined, { year: "numeric", month: "short", day: "numeric" });
}

function timelineProgress(status: string, orderType?: string): { completedThrough: number; currentIndex: number | null } {
  const raw = status.toLowerCase().trim();
  const compact = raw.replace(/\s+/g, "_");
  const isBuy = orderType?.toLowerCase() === "buy";

  if (compact === "pending") return { completedThrough: 0, currentIndex: 1 };
  if (compact === "confirmed") return { completedThrough: 1, currentIndex: 2 };
  if (compact === "in_transit" || raw.includes("transit")) return { completedThrough: 2, currentIndex: 3 };
  if (compact === "active") {
    return isBuy
      ? { completedThrough: 3, currentIndex: null }
      : { completedThrough: 4, currentIndex: null };
  }
  if (isBuy && (compact === "returned" || compact === "bought_out")) {
    return { completedThrough: 3, currentIndex: null };
  }
  if (compact === "returned") return { completedThrough: 5, currentIndex: null };
  if (compact === "bought_out") return { completedThrough: 6, currentIndex: null };
  return { completedThrough: 0, currentIndex: 1 };
}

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

function isShortTimeline(status: string): boolean {
  const raw = status.toLowerCase().trim();
  const compact = raw.replace(/\s+/g, "_");
  return compact === "cancelled" || compact === "canceled" || compact === "dispatch_failed" || raw.includes("dispatch failed");
}

function OrderTimeline({
  status,
  orderType,
  cancelInfo,
}: {
  status: string;
  orderType?: string;
  cancelInfo?: OrderCancelInfoApi | null;
}) {
  const raw = status.toLowerCase().trim();
  const compact = raw.replace(/\s+/g, "_");
  if (compact === "cancelled" || compact === "canceled") {
    return (
      <p className="text-sm text-muted-foreground">
        {cancelInfo?.label ?? "This product was cancelled."}
      </p>
    );
  }
  if (compact === "dispatch_failed" || raw.includes("dispatch failed")) {
    return <p className="text-sm text-muted-foreground">No vendor accepted this product.</p>;
  }
  const { completedThrough, currentIndex } = timelineProgress(status, orderType);
  const steps = getTimelineSteps(orderType, status);

  return (
    <ol className="relative space-y-0">
      {steps.map((step, i) => {
        const isDone = i <= completedThrough;
        const isCurrent = currentIndex === i;
        const isUpcoming = !isDone && !isCurrent;
        return (
          <li key={step.key} className="relative flex gap-3 pb-4 last:pb-0 sm:gap-4 sm:pb-5">
            {i < steps.length - 1 ? (
              <div
                className={cn(
                  "absolute left-[17px] top-9 h-[calc(100%-0.5rem)] w-px",
                  isDone ? "bg-foreground/25" : "bg-border",
                )}
                aria-hidden
              />
            ) : null}
            <div className="relative z-10 flex shrink-0 flex-col items-center">
              <div
                className={cn(
                  "flex h-9 w-9 items-center justify-center rounded-full border-2 text-xs font-medium transition-colors",
                  isDone && "border-foreground bg-foreground text-background",
                  isCurrent && "border-foreground bg-background text-foreground shadow-sm",
                  isUpcoming && "border-border bg-muted text-muted-foreground",
                )}
              >
                {isDone ? <Check className="h-4 w-4" strokeWidth={2.5} /> : null}
                {isCurrent ? <span className="h-2 w-2 rounded-full bg-foreground" aria-hidden /> : null}
              </div>
            </div>
            <div className="min-w-0 pt-1">
              <p className={cn("font-medium leading-tight", isUpcoming ? "text-muted-foreground" : "text-foreground")}>
                {step.label}
              </p>
              {isCurrent ? <p className="mt-1 text-xs text-muted-foreground">In progress</p> : null}
              {!isCurrent && step.key === "active" && status.trim().toLowerCase() === "active" && orderType?.toLowerCase() !== "buy" ? (
                <p className="mt-1 text-xs text-emerald-700 dark:text-emerald-300">Current status</p>
              ) : null}
              {!isCurrent && step.key === "bought_out" && status.trim().toLowerCase() === "bought_out" ? (
                <p className="mt-1 text-xs text-emerald-700 dark:text-emerald-300">Purchased by customer</p>
              ) : null}
            </div>
          </li>
        );
      })}
    </ol>
  );
}

function getBaseOrderNumber(orderNumber: string): string {
  return orderNumber.split("-").slice(0, 3).join("-");
}

function itemPayout(item: VendorOrderApiDto): number {
  return item.vendorSubtotalAmount && item.vendorSubtotalAmount > 0
    ? item.vendorSubtotalAmount
    : item.totalAmount;
}

/** Buy lines have no deposit. A rental line stores product deposit × quantity. */
function itemDeposit(item: VendorOrderApiDto): number {
  if (item.orderType?.toLowerCase() === "buy") return 0;
  return Number(item.depositAmount ?? 0);
}

function formatRupee(value: number): string {
  const rounded = Math.round(value * 100) / 100;
  const hasPaise = Math.abs(rounded % 1) > 0.001;
  return rounded.toLocaleString("en-IN", {
    minimumFractionDigits: hasPaise ? 2 : 0,
    maximumFractionDigits: hasPaise ? 2 : 0,
  });
}

function VendorPayoutBreakdown({
  order,
  paidExtensions,
}: {
  order: VendorOrderApiDto;
  paidExtensions: PendingExtensionDto[];
}) {
  const total = itemPayout(order);
  const extensionTotal = paidExtensions.reduce((sum, ext) => sum + extensionVendorPayout(ext), 0);
  const original = Math.max(0, Math.round((total - extensionTotal) * 100) / 100);
  return (
    <div className="mt-auto space-y-1.5 rounded-b-lg border-t border-border/70 bg-muted/40 px-4 py-3 text-sm sm:px-6">
      {paidExtensions.length > 0 ? (
        <>
          <div className="flex items-center justify-between gap-3 text-muted-foreground">
            <span>Original rental</span>
            <span className="tabular-nums">₹{formatRupee(original)}</span>
          </div>
          {paidExtensions.map((ext) => (
            <div key={ext.extensionId} className="flex items-center justify-between gap-3 text-muted-foreground">
              <span>Extension · {ext.additionalDays} day{ext.additionalDays === 1 ? "" : "s"}</span>
              <span className="tabular-nums">₹{formatRupee(extensionVendorPayout(ext))}</span>
            </div>
          ))}
        </>
      ) : null}
      <div className="flex items-center justify-between gap-3">
        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Your payout</p>
        <p className="text-base font-semibold tabular-nums text-emerald-700 dark:text-emerald-400 sm:text-lg">
          ₹{formatRupee(total)}
        </p>
      </div>
    </div>
  );
}

function reuseImageUrls(
  previous: VendorOrderImageApiDto[] | undefined,
  next: VendorOrderImageApiDto[],
): VendorOrderImageApiDto[] {
  if (!previous?.length) return next;
  const prior = new Map(previous.map((photo) => [photo.id, photo]));
  return next.map((photo) => {
    const kept = prior.get(photo.id);
    if (!kept) return photo;
    return {
      ...photo,
      fileUrl: kept.fileUrl || photo.fileUrl,
      thumbnailUrl: kept.thumbnailUrl || photo.thumbnailUrl,
    };
  });
}

function mergeImageRequest(
  previous: VendorOrderImageRequestApiDto | null,
  next: VendorOrderImageRequestApiDto | null,
): VendorOrderImageRequestApiDto | null {
  if (!next || !previous) return next;
  return {
    ...next,
    images: reuseImageUrls(previous.images, next.images),
    options: next.options?.map((option) => {
      const prior = previous.options?.find((row) => row.id === option.id);
      return { ...option, images: reuseImageUrls(prior?.images, option.images) };
    }),
  };
}

function addImageToRequest(
  previous: VendorOrderImageRequestApiDto,
  uploaded: VendorOrderImageApiDto,
  optionId: string,
): VendorOrderImageRequestApiDto {
  const images = [...previous.images.filter((photo) => photo.id !== uploaded.id), uploaded];
  return {
    ...previous,
    images,
    options: previous.options?.map((option) =>
      option.id === optionId
        ? { ...option, images: [...option.images.filter((photo) => photo.id !== uploaded.id), uploaded] }
        : option,
    ),
  };
}

function removeImageFromRequest(
  previous: VendorOrderImageRequestApiDto,
  imageId: string,
): VendorOrderImageRequestApiDto {
  return {
    ...previous,
    images: previous.images.filter((photo) => photo.id !== imageId),
    options: previous.options?.map((option) => ({
      ...option,
      images: option.images.filter((photo) => photo.id !== imageId),
    })),
  };
}

function VendorOptionEmptySlot() {
  return (
    <div
      className="flex aspect-square w-full flex-col items-center justify-center gap-1 rounded-xl bg-muted/55 px-1 ring-1 ring-inset ring-border/70 dark:bg-muted/25"
      aria-label="No image"
    >
      <ImageOff className="h-5 w-5 text-muted-foreground/55" />
      <span className="text-[9px] font-medium uppercase tracking-[0.08em] text-muted-foreground/80">
        Empty
      </span>
    </div>
  );
}

function VendorOptionAddSlot({
  busy,
  disabled,
  onAdd,
}: {
  busy: boolean;
  disabled: boolean;
  onAdd: () => void;
}) {
  return (
    <button
      type="button"
      onClick={onAdd}
      disabled={disabled}
      className="flex aspect-square w-full flex-col items-center justify-center gap-1.5 rounded-xl bg-muted/40 text-muted-foreground ring-1 ring-inset ring-border/70 transition-colors hover:bg-primary/5 hover:text-primary hover:ring-primary/30 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary/40 disabled:opacity-60"
    >
      <span className="flex h-8 w-8 items-center justify-center rounded-full bg-background shadow-sm ring-1 ring-border/60">
        {busy ? <Loader2 className="h-4 w-4 animate-spin" /> : <ImagePlus className="h-4 w-4" />}
      </span>
      <span className="text-[9px] font-semibold uppercase tracking-[0.08em]">
        {busy ? "Uploading" : "Add"}
      </span>
    </button>
  );
}

function OptionNoteField({
  initial,
  maxLength,
  disabled,
  saving,
  optionLabel,
  onSave,
}: {
  initial: string;
  maxLength: number;
  disabled: boolean;
  saving: boolean;
  optionLabel: string;
  onSave: (value: string) => void;
}) {
  const [value, setValue] = useState(initial);
  const [editorOpen, setEditorOpen] = useState(false);
  const [viewOpen, setViewOpen] = useState(false);

  useEffect(() => {
    setValue(initial);
  }, [initial]);

  const saved = initial.trim();

  const openEditor = () => {
    setValue(initial);
    setViewOpen(false);
    setEditorOpen(true);
  };

  const saveAndClose = () => {
    onSave(value.trim());
    setEditorOpen(false);
  };

  return (
    <>
      {saved ? (
        <div className="flex flex-wrap items-center gap-1">
          <button
            type="button"
            className="inline-flex h-7 w-7 items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
            aria-label={`View description for ${optionLabel}`}
            onClick={() => setViewOpen(true)}
          >
            <Info className="h-3.5 w-3.5" />
          </button>
          {disabled ? (
            <button
              type="button"
              className="text-xs font-medium text-muted-foreground hover:text-foreground hover:underline"
              onClick={() => setViewOpen(true)}
            >
              View description
            </button>
          ) : (
            <button
              type="button"
              className="inline-flex items-center gap-1 rounded-md px-1.5 py-1 text-xs font-medium text-primary hover:underline"
              onClick={openEditor}
            >
              <Pencil className="h-3 w-3" />
              Edit
            </button>
          )}
        </div>
      ) : disabled ? null : (
        <button
          type="button"
          className="inline-flex items-center gap-1 text-xs font-medium text-muted-foreground transition-colors hover:text-foreground"
          onClick={openEditor}
        >
          <Plus className="h-3.5 w-3.5" />
          Add optional description?
        </button>
      )}

      <Dialog open={editorOpen} onOpenChange={setEditorOpen}>
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>{saved ? "Edit description" : "Add description"} · {optionLabel}</DialogTitle>
          </DialogHeader>
          <Textarea
            autoFocus
            value={value}
            maxLength={maxLength}
            placeholder="e.g. front view, serial plate"
            className="min-h-[140px] text-sm"
            onChange={(e) => setValue(e.target.value)}
          />
          <div className="flex items-center justify-between gap-2">
            <p className="text-[11px] tabular-nums text-muted-foreground">
              {saving ? "Saving…" : `${value.length}/${maxLength}`}
            </p>
            <DialogFooter className="mt-0">
              <Button type="button" variant="ghost" onClick={() => setEditorOpen(false)}>
                Cancel
              </Button>
              <Button type="button" onClick={saveAndClose} disabled={saving}>
                Save
              </Button>
            </DialogFooter>
          </div>
        </DialogContent>
      </Dialog>

      <Dialog open={viewOpen} onOpenChange={setViewOpen}>
        <DialogContent className="flex max-h-[min(92dvh,720px)] flex-col gap-0 overflow-hidden p-0 sm:max-w-lg">
          <DialogHeader className="border-b border-border px-4 py-3 pr-12">
            <DialogTitle className="text-base font-semibold">{optionLabel}</DialogTitle>
          </DialogHeader>
          <div className="min-h-0 flex-1 overflow-y-auto px-4 py-4">
            <p className="whitespace-pre-wrap break-words text-sm leading-relaxed text-foreground">
              {saved}
            </p>
          </div>
          {!disabled ? (
            <DialogFooter className="border-t border-border px-4 py-3">
              <Button type="button" variant="secondary" onClick={openEditor}>
                Edit
              </Button>
            </DialogFooter>
          ) : null}
        </DialogContent>
      </Dialog>
    </>
  );
}

/** Keep photo requests and order status in sync while vendor stays on this page. */
const VENDOR_ORDER_POLL_MS = 5_000;

const VendorOrderDetail = () => {
  const { orderId } = useParams();
  const navigate = useNavigate();
  const { user } = useAuth();

  const [selectedItemId, setSelectedItemId] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [hasLoadedOrder, setHasLoadedOrder] = useState(false);
  const [updating, setUpdating] = useState(false);
  const [order, setOrder] = useState<VendorOrderApiDto | null>(null);
  const [allOrders, setAllOrders] = useState<VendorOrderApiDto[]>([]);
  const [continuations, setContinuations] = useState<OrderContinuationsDto | null>(null);

  const [dispatchDialogOpen, setDispatchDialogOpen] = useState(false);
  const [returnDialogOpen, setReturnDialogOpen] = useState(false);
  const [returnIssue, setReturnIssue] = useState(false);
  const [returnDamage, setReturnDamage] = useState("");
  const [returnReason, setReturnReason] = useState("");
  const [returnPhotos, setReturnPhotos] = useState<File[]>([]);
  const [returnPhotoPreviews, setReturnPhotoPreviews] = useState<string[]>([]);
  const [damagePreviewUrl, setDamagePreviewUrl] = useState<string | null>(null);
  const returnPhotoInputRef = useRef<HTMLInputElement>(null);
  const [serialDialogMode, setSerialDialogMode] = useState<"dispatch" | "assign">("dispatch");
  const [dispatchAssetTags, setDispatchAssetTags] = useState<string[]>([]);
  const [availableAssets, setAvailableAssets] = useState<VendorProductAssetApiDto[]>([]);
  const [loadingAssets, setLoadingAssets] = useState(false);
  const [openDropdowns, setOpenDropdowns] = useState<Record<number, boolean>>({});
  const [imageRequest, setImageRequest] = useState<VendorOrderImageRequestApiDto | null>(null);
  const [imageRequestLoading, setImageRequestLoading] = useState(false);
  /** Open photo requests across the order group — for item-list badges. */
  const [groupPhotoMeta, setGroupPhotoMeta] = useState<Map<string, { count: number }>>(new Map());
  const [uploadingOrderImage, setUploadingOrderImage] = useState(false);
  const [uploadOptionId, setUploadOptionId] = useState<string | null>(null);
  const [uploadSlotIndex, setUploadSlotIndex] = useState<number | null>(null);
  const [savingOptionId, setSavingOptionId] = useState<string | null>(null);
  const [deletingOrderImageId, setDeletingOrderImageId] = useState<string | null>(null);
  const [prescriptionFiles, setPrescriptionFiles] = useState<CustomerPrescriptionFileApi[]>([]);
  const [previewImageUrl, setPreviewImageUrl] = useState<string | null>(null);
  const [pendingSlotPreviews, setPendingSlotPreviews] = useState<Record<string, string>>({});
  const [clearDescriptionPrompt, setClearDescriptionPrompt] = useState<{
    optionId: string;
    label: string;
  } | null>(null);
  const liveRefreshInFlight = useRef(false);
  const orderImageInputRef = useRef<HTMLInputElement>(null);
  const orderImageUploadTargetRef = useRef<{ optionId: string; slotIndex: number } | null>(null);

  const currentItemId = selectedItemId || orderId;

  useEffect(() => {
    setSelectedItemId(null);
  }, [orderId]);

  const loadOrder = async (
    itemId?: string | null,
    options?: { silent?: boolean },
  ) => {
    const id = itemId ?? currentItemId;
    if (!user || !id) return;
    try {
      if (!options?.silent) setLoading(true);
      const row = await vendorOnboardingApi.getVendorOrder(user.id, id);
      setOrder(row);
      try {
        setPrescriptionFiles(await vendorOnboardingApi.getVendorOrderPrescriptions(user.id, id));
      } catch {
        setPrescriptionFiles([]);
      }
      try {
        const conts = await vendorOnboardingApi.getVendorOrderContinuations(id);
        setContinuations(conts);
      } catch (err) {
        console.error("Failed to load continuations", err);
        setContinuations(null);
      }
    } catch (error) {
      if (!options?.silent) {
        const message = error instanceof Error ? error.message : "Failed to load order detail.";
        toast.error(message);
      }
    } finally {
      if (!options?.silent) {
        setLoading(false);
        setHasLoadedOrder(true);
      }
    }
  };

  const loadAllOrders = async () => {
    if (!user || !currentItemId) return;
    try {
      const rows = await vendorOnboardingApi.getVendorOrderGroup(user.id, currentItemId, { quiet: true });
      setAllOrders(rows);
    } catch (error) {
      console.error("Failed to load vendor orders for grouping", error);
    }
  };

  useEffect(() => {
    setHasLoadedOrder(false);
  }, [orderId]);

  useEffect(() => {
    void loadOrder(currentItemId);
  }, [user?.id, currentItemId]);

  useEffect(() => {
    void loadAllOrders();
  }, [user?.id, currentItemId]);

  const loadImageRequest = useCallback(
    async (itemId?: string | null, options?: { silent?: boolean }) => {
      const id = itemId ?? currentItemId;
      if (!user?.id || !id) {
        setImageRequest(null);
        return;
      }
      try {
        if (!options?.silent) setImageRequestLoading(true);
        const row = await vendorOnboardingApi.getVendorOrderImageRequest(user.id, id);
        setImageRequest((prev) => mergeImageRequest(prev, row));
      } catch (error) {
        console.error("Failed to load order photo request", error);
        setImageRequest(null);
      } finally {
        if (!options?.silent) setImageRequestLoading(false);
      }
    },
    [user?.id, currentItemId],
  );

  useEffect(() => {
    void loadImageRequest(currentItemId);
  }, [loadImageRequest, currentItemId]);

  const orderImages = imageRequest?.images ?? [];
  const photoOptions = imageRequest?.options?.length ? imageRequest.options : [];
  const maxDescriptionLength = imageRequest?.maxDescriptionLength ?? 500;
  const maxImagesPerOption = imageRequest?.maxImagesPerOption ?? 3;
  const selectedPhotoOption = photoOptions.find((o) => o.id === imageRequest?.selectedOptionId);
  const canUploadOrderImages = Boolean(imageRequest) && (
    (order?.status.trim().toLowerCase() === "confirmed") ||
    (order?.status.trim().toLowerCase().replace(/\s+/g, "_") === "in_transit") ||
    (order?.status.trim().toLowerCase() === "pending")
  );

  const orderGroupItems = useMemo(() => {
    if (!order) return [];
    const baseNum = getBaseOrderNumber(order.orderNumber);
    if (!baseNum) return [order];
    const matches = allOrders.filter(
      (o) => o.orderNumber && getBaseOrderNumber(o.orderNumber) === baseNum,
    );
    if (matches.length === 0) return [order];
    const hasCurrent = matches.some((o) => o.orderId === order.orderId);
    const items = hasCurrent
      ? matches
      : [order, ...matches.filter((o) => o.orderId !== order.orderId)];
    return [...items].sort((a, b) => a.orderNumber.localeCompare(b.orderNumber));
  }, [order, allOrders]);

  const groupPhotoKey = useMemo(
    () => orderGroupItems.map((item) => item.orderId).join("|"),
    [orderGroupItems],
  );

  const loadGroupPhotoMeta = useCallback(async () => {
    if (!user?.id || !groupPhotoKey) {
      setGroupPhotoMeta(new Map());
      return;
    }
    const ids = groupPhotoKey.split("|").filter(Boolean);
    const entries = await Promise.all(
      ids.map(async (id) => {
        try {
          const row = await vendorOnboardingApi.getVendorOrderImageRequest(user.id, id);
          if (!row) return [id, null] as const;
          return [id, { count: row.images?.length ?? 0 }] as const;
        } catch {
          return [id, null] as const;
        }
      }),
    );
    const map = new Map<string, { count: number }>();
    for (const [id, meta] of entries) {
      if (meta) map.set(id, meta);
    }
    setGroupPhotoMeta(map);
  }, [user?.id, groupPhotoKey]);

  const refreshLive = useCallback(async () => {
    if (!user?.id || !currentItemId || liveRefreshInFlight.current) return;
    liveRefreshInFlight.current = true;
    try {
      await Promise.all([
        loadOrder(currentItemId, { silent: true }),
        loadAllOrders(),
        loadImageRequest(currentItemId, { silent: true }),
        loadGroupPhotoMeta(),
      ]);
    } finally {
      liveRefreshInFlight.current = false;
    }
  }, [user?.id, currentItemId, loadImageRequest, loadGroupPhotoMeta]);

  useEffect(() => {
    void loadGroupPhotoMeta();
  }, [loadGroupPhotoMeta, imageRequest?.id, orderImages.length]);

  useEffect(() => {
    if (!user?.id || !currentItemId) return;

    const interval = window.setInterval(() => {
      void refreshLive();
    }, VENDOR_ORDER_POLL_MS);

    return () => window.clearInterval(interval);
  }, [user?.id, currentItemId, refreshLive]);

  useEffect(() => {
    if (!user?.id || !currentItemId) return;

    const handleFocus = () => {
      void refreshLive();
    };

    window.addEventListener("focus", handleFocus);
    return () => window.removeEventListener("focus", handleFocus);
  }, [user?.id, currentItemId, refreshLive]);

  const groupPayoutAmount = useMemo(
    () => orderGroupItems.reduce((sum, item) => sum + (orderShowsVendorPayout(item.status) ? itemPayout(item) : 0), 0),
    [orderGroupItems],
  );

  const groupDepositAmount = useMemo(
    () => orderGroupItems.reduce((sum, item) => sum + itemDeposit(item), 0),
    [orderGroupItems],
  );

  const groupHasRental = useMemo(
    () => orderGroupItems.some((item) => item.orderType?.toLowerCase() !== "buy"),
    [orderGroupItems],
  );

  const baseOrderNumber = useMemo(
    () => (order?.orderNumber ? getBaseOrderNumber(order.orderNumber) : ""),
    [order],
  );

  const activeOrder = useMemo(
    () => orderGroupItems.find((item) => item.orderId === currentItemId) ?? order,
    [orderGroupItems, currentItemId, order],
  );

  const resetDispatchState = useCallback(() => {
    setDispatchAssetTags([]);
    setAvailableAssets([]);
    setOpenDropdowns({});
    setLoadingAssets(false);
  }, []);

  const loadDispatchAssets = useCallback(
    async (listingId: string, productVariantId?: string) => {
      if (!user) return;
      setLoadingAssets(true);
      setAvailableAssets([]);
      try {
        const data = await vendorOnboardingApi.getVendorProductAssets(user.id, listingId);
        setAvailableAssets(filterAssetsForOrder(data, listingId, productVariantId));
      } catch (error) {
        console.error("Failed to load dispatch assets", error);
        setAvailableAssets([]);
      } finally {
        setLoadingAssets(false);
      }
    },
    [user?.id],
  );

  useEffect(() => {
    if (!dispatchDialogOpen || !activeOrder || !user) return;

    const existingTags = (activeOrder.assignedAssetTags ?? []).filter((tag) => tag.trim() !== "");
    setDispatchAssetTags(
      existingTags.length > 0 ? existingTags : new Array(activeOrder.quantity).fill(""),
    );
    setOpenDropdowns({});

    if (existingTags.length > 0) {
      setAvailableAssets([]);
      setLoadingAssets(false);
      return;
    }

    void loadDispatchAssets(activeOrder.listingId, activeOrder.productVariantId);
  }, [
    dispatchDialogOpen,
    activeOrder?.orderId,
    activeOrder?.listingId,
    activeOrder?.productVariantId,
    activeOrder?.quantity,
    activeOrder?.assignedAssetTags,
    user?.id,
    loadDispatchAssets,
  ]);

  const handleDispatchDialogChange = (open: boolean) => {
    setDispatchDialogOpen(open);
    if (!open) {
      resetDispatchState();
      setSerialDialogMode("dispatch");
    }
  };

  const openAssignSerialsDialog = () => {
    setSerialDialogMode("assign");
    setDispatchDialogOpen(true);
  };

  const handleSelectItem = (itemId: string) => {
    if (itemId === currentItemId) return;
    handleDispatchDialogChange(false);
    const fromList = allOrders.find((o) => o.orderId === itemId);
    if (fromList) {
      setOrder(fromList);
      setContinuations(null);
    }
    setSelectedItemId(itemId);
  };

  const handleStatusChange = async (
    status: "in_transit" | "active" | "returned",
    returnClaim?: { damageAmount: number; damageReason?: string | null },
  ) => {
    const dispatchOrder = activeOrder ?? order;
    if (!dispatchOrder) return;

    const existingTags = (dispatchOrder.assignedAssetTags ?? []).filter((t) => t.trim() !== "");

    if (status === "in_transit" && !dispatchDialogOpen) {
      setSerialDialogMode("dispatch");
      setDispatchDialogOpen(true);
      return;
    }

    if (!user || !currentItemId) return;

    const tagsToAssign =
      status === "in_transit" || status === "active"
        ? existingTags.length > 0
          ? []
          : dispatchAssetTags.filter((t) => t.trim() !== "")
        : [];

    if (tagsToAssign.length > 0 && hasDuplicateAssetTags(tagsToAssign)) {
      toast.error("Each item needs a unique serial number. Remove duplicates and try again.");
      return;
    }

    try {
      setUpdating(true);
      const assetTagsToSubmit =
        status === "in_transit" || status === "active"
          ? existingTags.length > 0
            ? undefined
            : tagsToAssign
          : undefined;
      if (status === "returned" && (returnClaim?.damageAmount ?? 0) > 0) {
        await vendorOnboardingApi.markProductReturned(
          user.id,
          currentItemId,
          returnClaim!.damageAmount,
          returnClaim?.damageReason ?? "",
          returnPhotos,
        );
      } else {
        await vendorOnboardingApi.updateVendorOrderStatus(
          user.id,
          currentItemId,
          status,
          assetTagsToSubmit,
          status === "returned" ? (returnClaim ?? { damageAmount: 0 }) : undefined,
        );
      }
      toast.success(status === "returned" ? "Product marked returned." : "Order status updated.");
      handleDispatchDialogChange(false);
      setReturnDialogOpen(false);
      await Promise.all([loadOrder(currentItemId), loadAllOrders(), loadImageRequest(currentItemId)]);
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to update status.";
      toast.error(message);
    } finally {
      setUpdating(false);
    }
  };

  const handleAssignSerials = async () => {
    const dispatchOrder = activeOrder ?? order;
    if (!dispatchOrder || !user || !currentItemId) return;

    const tagsToAssign = dispatchAssetTags.map((t) => t.trim()).filter(Boolean);
    if (tagsToAssign.length !== dispatchOrder.quantity) {
      toast.error(
        dispatchOrder.quantity === 1
          ? "Enter a serial number for this item."
          : `Enter ${dispatchOrder.quantity} unique serial numbers.`,
      );
      return;
    }
    if (hasDuplicateAssetTags(tagsToAssign)) {
      toast.error("Each item needs a unique serial number. Remove duplicates and try again.");
      return;
    }

    try {
      setUpdating(true);
      await vendorOnboardingApi.assignVendorOrderAssets(user.id, currentItemId, tagsToAssign);
      toast.success("Serial number saved.");
      handleDispatchDialogChange(false);
      await Promise.all([loadOrder(currentItemId), loadAllOrders(), loadImageRequest(currentItemId)]);
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to save serial number.";
      toast.error(message);
    } finally {
      setUpdating(false);
    }
  };

  const handleCancel = async () => {
    if (!user || !currentItemId) return;
    try {
      setUpdating(true);
      await vendorOnboardingApi.cancelAssignedVendorOrder(user.id, currentItemId);
      toast.success("Order reassigned. Any photo request for this item was closed.");
      navigate("/vendor/orders");
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to cancel order.";
      toast.error(message);
      setUpdating(false);
    }
  };

  const handleOrderImagePick = async (files: FileList | null) => {
    const target = orderImageUploadTargetRef.current;
    const optionId = target?.optionId ?? uploadOptionId;
    const startSlot = target?.slotIndex ?? 0;
    if (!files?.length || !user?.id || !currentItemId || !imageRequest || !optionId) return;
    const option = photoOptions.find((o) => o.id === optionId);
    const occupied = new Set((option?.images ?? []).map((photo) => photo.sortOrder));
    const emptySlots = Array.from({ length: maxImagesPerOption }, (_, slot) => slot).filter(
      (slot) => !occupied.has(slot),
    );
    const orderedSlots = [
      ...emptySlots.filter((slot) => slot >= startSlot),
      ...emptySlots.filter((slot) => slot < startSlot),
    ];
    if (orderedSlots.length === 0) {
      toast.error(`This option already has ${maxImagesPerOption} photos. Remove one to upload a different photo.`);
      return;
    }
    const picked = Array.from(files).slice(0, orderedSlots.length);
    const objectUrls: string[] = [];
    try {
      setUploadingOrderImage(true);
      const nextPending: Record<string, string> = {};
      for (let i = 0; i < picked.length; i++) {
        const previewUrl = URL.createObjectURL(picked[i]);
        objectUrls.push(previewUrl);
        nextPending[`${optionId}:${orderedSlots[i]}`] = previewUrl;
      }
      setPendingSlotPreviews((current) => ({ ...current, ...nextPending }));
      for (let i = 0; i < picked.length; i++) {
        const file = picked[i];
        if (!file.type.startsWith("image/")) {
          toast.error("Only image files are allowed.");
          return;
        }
        if (file.size > 5 * 1024 * 1024) {
          toast.error(`${file.name} is larger than 5 MB.`);
          return;
        }
        const uploaded = await vendorOnboardingApi.uploadVendorOrderImage(
          user.id,
          currentItemId,
          file,
          optionId,
          orderedSlots[i],
        );
        setImageRequest((prev) => (prev ? addImageToRequest(prev, uploaded, optionId) : prev));
      }
      toast.success(picked.length === 1 ? "Photo uploaded." : `${picked.length} photos uploaded.`);
      await loadImageRequest(currentItemId, { silent: true });
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to upload photo.";
      toast.error(message);
    } finally {
      objectUrls.forEach((url) => URL.revokeObjectURL(url));
      setPendingSlotPreviews({});
      setUploadingOrderImage(false);
      setUploadOptionId(null);
      setUploadSlotIndex(null);
      orderImageUploadTargetRef.current = null;
      if (orderImageInputRef.current) orderImageInputRef.current.value = "";
    }
  };

  const handleSaveOptionDescription = async (optionId: string, description: string) => {
    if (!user?.id || !currentItemId) return;
    const option = photoOptions.find((o) => o.id === optionId);
    if ((option?.description ?? "") === description) return;
    try {
      setSavingOptionId(optionId);
      const row = await vendorOnboardingApi.updateVendorOrderImageOption(
        user.id,
        currentItemId,
        optionId,
        description,
      );
      setImageRequest(row);
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to save description.";
      toast.error(message);
    } finally {
      setSavingOptionId(null);
    }
  };

  const handleDeleteOrderImage = async (imageId: string, optionId: string) => {
    if (!user?.id || !currentItemId) return;
    const option = photoOptions.find((o) => o.id === optionId);
    const hadDescription = Boolean(option?.description?.trim());
    const label = option?.label ?? "this option";
    try {
      setDeletingOrderImageId(imageId);
      await vendorOnboardingApi.deleteVendorOrderImage(user.id, currentItemId, imageId);
      setImageRequest((prev) => (prev ? removeImageFromRequest(prev, imageId) : prev));
      toast.success("Photo removed.");
      await loadImageRequest(currentItemId, { silent: true });
      if (hadDescription && (option?.images.length ?? 1) <= 1) {
        setClearDescriptionPrompt({ optionId, label });
      }
    } catch (error) {
      const message = error instanceof Error ? error.message : "Failed to remove photo.";
      toast.error(message);
    } finally {
      setDeletingOrderImageId(null);
    }
  };

  const handleClearOptionDescription = async () => {
    const prompt = clearDescriptionPrompt;
    if (!prompt) return;
    setClearDescriptionPrompt(null);
    await handleSaveOptionDescription(prompt.optionId, "");
  };

  const hasPendingRequests = Boolean(continuations && (continuations.pendingExtensions.length > 0 || continuations.pendingBuyouts.length > 0));

  const isDetailSynced = Boolean(order && order.orderId === currentItemId);
  const actionsLocked = updating || loading || !isDetailSynced;

  const normalizedStatus = order?.status.trim().toLowerCase() ?? "";
  const canMarkTransit = normalizedStatus === "confirmed" && !hasPendingRequests;
  const canMarkActive = (normalizedStatus === "in transit" || normalizedStatus === "in_transit") && !hasPendingRequests;
  const canMarkReturned = normalizedStatus === "active" && order?.orderType.toLowerCase() !== "buy" && !hasPendingRequests;
  const canCancel = normalizedStatus === "confirmed" && !hasPendingRequests;

  const handleCancelBuyout = async (buyoutId: string) => {
    if (!currentItemId) return;
    try {
      setUpdating(true);
      await vendorOnboardingApi.cancelVendorBuyout(currentItemId, buyoutId);
      toast.success("Buyout request cancelled.");
      await Promise.all([loadOrder(currentItemId), loadAllOrders()]);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Failed to cancel request.");
    } finally {
      setUpdating(false);
    }
  };

  const handleApproveBuyout = async (buyoutId: string) => {
    if (!currentItemId) return;
    try {
      setUpdating(true);
      await vendorOnboardingApi.approveVendorBuyout(currentItemId, buyoutId);
      toast.success("Buyout request approved.");
      await Promise.all([loadOrder(currentItemId), loadAllOrders()]);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Failed to approve request.");
    } finally {
      setUpdating(false);
    }
  };

  const handleCancelExtension = async (extensionId: string) => {
    if (!currentItemId) return;
    try {
      setUpdating(true);
      await vendorOnboardingApi.cancelVendorExtension(currentItemId, extensionId);
      toast.success("Extension request cancelled.");
      await Promise.all([loadOrder(currentItemId), loadAllOrders()]);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Failed to cancel request.");
    } finally {
      setUpdating(false);
    }
  };

  const handleApproveExtension = async (extensionId: string) => {
    if (!currentItemId) return;
    try {
      setUpdating(true);
      await vendorOnboardingApi.approveVendorExtension(currentItemId, extensionId);
      toast.success("Extension approved. The customer pays on the order page before the end date changes.");
      await Promise.all([loadOrder(currentItemId), loadAllOrders()]);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Failed to approve request.");
    } finally {
      setUpdating(false);
    }
  };

  const resetReturnForm = () => {
    setReturnIssue(false);
    setReturnDamage("");
    setReturnReason("");
    setReturnPhotos([]);
    setReturnPhotoPreviews((current) => {
      current.forEach((url) => URL.revokeObjectURL(url));
      return [];
    });
  };

  const addReturnPhotos = (list: FileList | File[] | null) => {
    if (!list || list.length === 0) return;
    const next = [...returnPhotos];
    for (const file of Array.from(list)) {
      if (next.length >= 3) {
        toast.error("You can add up to 3 damage photos.");
        break;
      }
      const type = file.type.toLowerCase();
      if (!["image/jpeg", "image/jpg", "image/png", "image/webp"].includes(type)) {
        toast.error("Damage photos must be JPG, PNG, or WebP.");
        continue;
      }
      if (file.size > 5 * 1024 * 1024) {
        toast.error("Each damage photo must be under 5 MB.");
        continue;
      }
      next.push(file);
    }
    setReturnPhotoPreviews((current) => {
      current.forEach((url) => URL.revokeObjectURL(url));
      return next.map((file) => URL.createObjectURL(file));
    });
    setReturnPhotos(next);
  };

  const removeReturnPhoto = (index: number) => {
    const next = returnPhotos.filter((_, i) => i !== index);
    setReturnPhotoPreviews((current) => {
      current.forEach((url) => URL.revokeObjectURL(url));
      return next.map((file) => URL.createObjectURL(file));
    });
    setReturnPhotos(next);
  };

  const nextAction = useMemo(() => {
    if (hasPendingRequests) return { label: "Review customer request", disabled: true };
    if (canMarkReturned) return { label: "Mark returned", action: () => {
      resetReturnForm();
      setReturnDialogOpen(true);
    } };
    if (canMarkActive) return { label: "Mark delivered", action: () => handleStatusChange("active") };
    if (canMarkTransit) return { label: "Mark out for delivery", action: () => handleStatusChange("in_transit") };
    return null;
  }, [canMarkActive, canMarkReturned, canMarkTransit, hasPendingRequests]);

  const damagePhotoUrls = useStableMediaUrls(order?.returnSettlement?.damageImageUrls ?? []);

  return (
    <div className="w-full min-w-0 space-y-4 sm:space-y-6">
      <BackLink to="/vendor/orders" label="Back to orders" />

      <Card className="overflow-hidden border-border/80 shadow-sm">
        {!order && !hasLoadedOrder ? (
          <CardContent className="p-4 sm:p-6">
            <PageLoaderSlot className="min-h-[8rem] py-0" />
          </CardContent>
        ) : (
          <CardContent className="p-4 sm:p-6">
            <div className="flex flex-col gap-4 sm:gap-6 lg:flex-row lg:items-start lg:justify-between">
              <div className="relative min-w-0 flex-1 space-y-1.5 lg:pr-8">
                <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Order Group</p>
                <h1 className="break-all text-xl font-bold tracking-tight tabular-nums sm:text-2xl lg:text-3xl">{baseOrderNumber}</h1>
                <p className="text-xs text-muted-foreground sm:text-sm">Consolidated fulfillment overview</p>
              </div>
              {orderGroupItems.some((item) => orderShowsVendorPayout(item.status)) ? (
                <div className="flex shrink-0 flex-col items-start border-t border-border pt-4 sm:pt-6 lg:border-l lg:border-t-0 lg:pl-8 lg:pt-0">
                  <p className="text-2xl font-bold tabular-nums tracking-tight sm:text-3xl">
                    ₹{formatRupee(groupPayoutAmount)}
                  </p>
                  <p className="mt-1 text-[11px] text-muted-foreground uppercase font-semibold tracking-wider sm:text-xs">
                    Estimated Vendor Payout{orderGroupItems.length > 1 ? " (Combined)" : ""}
                  </p>
                  {orderGroupItems.length > 1 && groupHasRental ? (
                    <p className="mt-1 text-xs tabular-nums text-muted-foreground">
                      Deposit held ₹{formatRupee(groupDepositAmount)}
                    </p>
                  ) : null}
                </div>
              ) : null}
            </div>
          </CardContent>
        )}
      </Card>

      {order && (
        <Card className="border-border/80 shadow-sm">
          <CardHeader className="p-4 pb-3 sm:p-6 sm:pb-4">
            <p className="text-lg font-semibold">Items in this Order</p>
            <p className="text-xs text-muted-foreground">
              Select an item below to track its individual timeline and fulfill actions.
            </p>
          </CardHeader>
          <CardContent className="space-y-3 px-4 pb-4 sm:px-6 sm:pb-6">
            {orderGroupItems.map((item) => {
              const isSelected = item.orderId === currentItemId;
              const imageUrl = resolveItemImageUrl(item);
              const photoMeta = groupPhotoMeta.get(item.orderId);
              const photoWaiting = photoMeta != null && photoMeta.count === 0;
              const photoReceived = photoMeta != null && photoMeta.count > 0;
              return (
                <button
                  key={item.orderId}
                  type="button"
                  onClick={() => handleSelectItem(item.orderId)}
                  className={cn(
                    "flex w-full min-w-0 flex-col overflow-hidden rounded-lg border p-3 text-left transition-all sm:flex-row sm:items-center sm:justify-between",
                    isSelected
                      ? "bg-accent/40 border-foreground/60 shadow-sm"
                      : "bg-transparent border-border/60 hover:bg-accent/20",
                  )}
                >
                  <div className="flex items-center gap-3 min-w-0">
                    {imageUrl ? (
                      <img
                        src={imageUrl}
                        alt={item.listingTitle}
                        className="h-10 w-10 shrink-0 rounded-md object-cover border border-border/40 bg-muted"
                        onError={retryOriginalOnImageError}
                      />
                    ) : (
                      <div className="h-10 w-10 shrink-0 rounded-md bg-muted border border-border/40 flex items-center justify-center text-[10px] text-muted-foreground">
                        No Img
                      </div>
                    )}
                    <div className="min-w-0">
                      <p className="truncate text-sm font-semibold text-foreground">{item.listingTitle}</p>
                      <p className="mt-0.5 break-words text-xs text-muted-foreground">
                        <span>Qty: {item.quantity}</span>
                        {item.orderNumber.includes("-") ? (
                          <span className="mt-0.5 block break-all tabular-nums sm:ml-2 sm:mt-0 sm:inline">· {item.orderNumber}</span>
                        ) : null}
                      </p>
                      {item.assignedAssetTags && item.assignedAssetTags.length > 0 ? (
                        <p className="mt-1.5 text-[10px] font-medium text-primary">
                          {item.assignedAssetTags.length} serial number
                          {item.assignedAssetTags.length === 1 ? "" : "s"} assigned
                        </p>
                      ) : canAssignOrderSerials(item.status) ? (
                        <p className="mt-1.5 text-[10px] font-medium text-muted-foreground">No serial number yet</p>
                      ) : null}
                      {photoWaiting ? (
                        <p className="mt-1 inline-flex items-center gap-1 text-[11px] font-semibold text-amber-700 dark:text-amber-300">
                          <Images className="h-3 w-3" />
                          Customer photos requested · upload needed
                        </p>
                      ) : null}
                      {photoReceived ? (
                        <p className="mt-1 inline-flex items-center gap-1 text-[11px] font-semibold text-emerald-700 dark:text-emerald-300">
                          <Images className="h-3 w-3" />
                          {photoMeta.count} customer photo{photoMeta.count === 1 ? "" : "s"} uploaded
                        </p>
                      ) : null}
                    </div>
                  </div>

                  <div className="mt-3 flex w-full min-w-0 items-center justify-between gap-2 sm:mt-0 sm:w-auto sm:justify-end sm:gap-3">
                    <div className="flex min-w-0 flex-wrap items-center gap-1.5">
                    {item.isExtended ? (
                      <span className="rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-bold text-amber-800 dark:bg-amber-900/40 dark:text-amber-300">
                        EXTENDED
                      </span>
                    ) : null}
                    {vendorClaimLabel(item.returnSettlement) ? (
                      <span className="max-w-full whitespace-normal rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-bold leading-snug text-sky-900 dark:bg-sky-950/50 dark:text-sky-200">
                        {vendorClaimLabel(item.returnSettlement)}
                      </span>
                    ) : null}
                    <span
                      title={formatOrderStatusTitle(item.status)}
                      className={cn(
                        "inline-flex shrink-0 items-center rounded-full",
                        orderStatusBadgeSizeClass,
                        orderStatusBadgeClass(item.status),
                      )}
                    >
                      {formatOrderStatusLabel(item.status)}
                    </span>
                    </div>
                    {orderShowsVendorPayout(item.status) || item.orderType?.toLowerCase() !== "buy" ? (
                      <div className="flex shrink-0 flex-col items-end">
                        {orderShowsVendorPayout(item.status) ? (
                          <span className="text-sm font-semibold tabular-nums">
                            ₹{formatRupee(itemPayout(item))}
                          </span>
                        ) : null}
                        {orderGroupItems.length > 1 && item.orderType?.toLowerCase() !== "buy" ? (
                          <span className="text-[11px] tabular-nums text-muted-foreground">
                            Deposit ₹{formatRupee(itemDeposit(item))}
                          </span>
                        ) : null}
                      </div>
                    ) : null}
                  </div>
                </button>
              );
            })}
          </CardContent>
        </Card>
      )}

      {order && user?.id ? (
        <VendorOrderEmergencyCard vendorId={user.id} orderId={activeOrder?.orderId ?? order.orderId} />
      ) : null}

      {order && (nextAction || hasPendingRequests) ? (
        <Card className="border-border/80 shadow-sm">
          <CardContent className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between sm:p-4">
            <div className="min-w-0">
              <p className="font-semibold">Next step</p>
              <p className="text-sm text-muted-foreground">
                Move the selected item forward when you've completed the required operation.
              </p>
            </div>
            {nextAction ? (
              <Button
                className="w-full shrink-0 sm:w-auto"
                onClick={() => nextAction.action && void nextAction.action()}
                disabled={actionsLocked || nextAction.disabled}
              >
                {nextAction.label}
              </Button>
            ) : (
              <Button variant="outline" className="w-full sm:w-auto" disabled>
                No action pending
              </Button>
            )}
          </CardContent>
        </Card>
      ) : null}

      {order && (
        <>
          {continuations && (continuations.pendingExtensions.length > 0 || continuations.pendingBuyouts.length > 0) && (
            <Card className="border-amber-200 bg-amber-50 shadow-sm dark:bg-amber-950/20 dark:border-amber-900/50">
              <CardHeader className="pb-2">
                <p className="text-lg font-semibold text-amber-900 dark:text-amber-400">Pending Customer Requests</p>
              </CardHeader>
              <CardContent className="pt-2 space-y-4">
                {continuations.pendingExtensions.map((ext) => (
                  <div key={ext.extensionId} className="flex flex-col sm:flex-row sm:items-start justify-between p-4 bg-white dark:bg-black/20 rounded-md border border-amber-100 dark:border-amber-900/30">
                    <div>
                      <p className="font-semibold text-sm">Rent Extension Request</p>
                      <p className="text-sm text-muted-foreground mt-1">
                        Customer wants to extend by <span className="font-medium">{ext.additionalDays} days</span>.
                      </p>
                      <div className="mt-3 grid grid-cols-2 gap-x-4 gap-y-1 text-xs bg-white/50 dark:bg-black/40 p-2 rounded border border-amber-200/50">
                        <p className="text-muted-foreground">Original End Date:</p>
                        <p className="font-medium text-right">{formatDetailDate(ext.originalEndDate)}</p>
                        <p className="text-muted-foreground">New End Date:</p>
                        <p className="font-medium text-right">{formatDetailDate(ext.newEndDate)}</p>
                        <p className="col-span-2 my-0.5 border-t border-amber-200/50"></p>
                        <p className="font-semibold text-amber-900 dark:text-amber-400">Your payout:</p>
                        <p className="font-bold text-right text-amber-900 dark:text-amber-400">₹{extensionVendorPayout(ext).toFixed(2)}</p>
                      </div>
                    </div>
                    {ext.status === "awaiting_payment" ? (
                      <p className="mt-4 text-sm text-amber-900 dark:text-amber-300 sm:mt-0 sm:max-w-[14rem] sm:text-right">
                        Approved. The customer still has to pay. The end date stays the same until then.
                      </p>
                    ) : (
                    <div className="mt-4 flex w-full gap-2 sm:mt-0 sm:w-auto sm:items-start">
                      <Button variant="outline" size="sm" className="flex-1 sm:flex-none" onClick={() => handleCancelExtension(ext.extensionId)} disabled={updating}>Reject</Button>
                      <Button size="sm" className="flex-1 sm:flex-none" onClick={() => handleApproveExtension(ext.extensionId)} disabled={updating}>Approve</Button>
                    </div>
                    )}
                  </div>
                ))}
                {continuations.pendingBuyouts.map((buy) => (
                  <div key={buy.buyoutId} className="flex flex-col sm:flex-row justify-between p-4 bg-white dark:bg-black/20 rounded-md border border-amber-100 dark:border-amber-900/30">
                    <div className="flex-1 max-w-sm">
                      <p className="font-semibold text-sm">Product Buyout Request</p>
                      <p className="text-sm text-muted-foreground mt-1">
                        Customer wants to buy this rented product permanently.
                      </p>
                      <div className="mt-3 grid grid-cols-2 gap-x-4 gap-y-1 text-xs bg-white/50 dark:bg-black/40 p-2 rounded border border-amber-200/50">
                        <p className="text-muted-foreground">Base Buyout Value:</p>
                        <p className="text-right">₹{buy.baseBuyoutAmount.toFixed(2)}</p>
                        <p className="text-muted-foreground">Rent Deduction:</p>
                        <p className="text-right text-emerald-600">-₹{buy.rentDeductionAmount.toFixed(2)}</p>
                        {/* Service fee UI hidden — keep for future re-enable */}
                        {false && (
                          <>
                            <p className="text-muted-foreground">Service Fee:</p>
                            <p className="text-right">₹{buy.serviceFeeAmount.toFixed(2)}</p>
                          </>
                        )}
                        <p className="text-muted-foreground">{formatGstRateLabel(buy.gstPercent)}:</p>
                        <p className="text-right">₹{buy.gstAmount.toFixed(2)}</p>
                        <p className="col-span-2 my-0.5 border-t border-amber-200/50"></p>
                        <p className="font-semibold text-amber-900 dark:text-amber-400">Total to Collect:</p>
                        <p className="font-bold text-right text-amber-900 dark:text-amber-400">₹{buy.totalAmount.toFixed(2)}</p>
                      </div>
                    </div>
                    <div className="mt-4 flex w-full gap-2 sm:mt-0 sm:w-auto sm:items-start">
                      <Button variant="outline" size="sm" className="flex-1 sm:flex-none" onClick={() => handleCancelBuyout(buy.buyoutId)} disabled={updating}>Reject</Button>
                      <Button size="sm" className="flex-1 sm:flex-none" onClick={() => handleApproveBuyout(buy.buyoutId)} disabled={updating}>Approve</Button>
                    </div>
                  </div>
                ))}
              </CardContent>
            </Card>
          )}

          <div className={cn(
            "grid items-start gap-4 sm:gap-6",
            isShortTimeline(order.status) ? "items-stretch lg:grid-cols-2" : "items-start lg:grid-cols-[minmax(260px,420px)_minmax(0,1fr)]",
          )}>
            {isShortTimeline(order.status) ? (
              <Card className="border-border/80 shadow-sm lg:col-span-2">
                <CardContent className="flex flex-col gap-2 p-4 sm:flex-row sm:items-center sm:justify-between sm:gap-6 sm:p-5">
                  <div className="min-w-0">
                    <p className="text-sm font-semibold">Order timeline</p>
                    <p className="mt-0.5 text-xs text-muted-foreground">
                      Tracking: <span className="font-semibold text-foreground">{order.listingTitle}</span>
                    </p>
                  </div>
                  <OrderTimeline status={order.status} orderType={order.orderType} cancelInfo={order.cancelInfo} />
                </CardContent>
              </Card>
            ) : (
            <Card className="border-border/80 shadow-sm">
              <CardHeader className="p-4 pb-2 sm:p-6 sm:pb-2">
                <p className="text-lg font-semibold">Order timeline</p>
                <p className="mt-0.5 text-xs text-muted-foreground">
                  Tracking: <span className="font-semibold text-foreground">{order.listingTitle}</span>
                </p>
              </CardHeader>
              <CardContent className="px-4 pb-4 pt-2 sm:px-6 sm:pb-6">
                <OrderTimeline status={order.status} orderType={order.orderType} cancelInfo={order.cancelInfo} />
              </CardContent>
            </Card>
            )}

            <div className={cn("flex flex-col gap-4 sm:gap-6", isShortTimeline(order.status) && "contents")}>
              <Card className={cn("border-border/80 shadow-sm", isShortTimeline(order.status) && "h-full")}>
                <CardHeader className="p-4 pb-3 sm:p-6 sm:pb-4">
                  <p className="text-lg font-semibold">Customer</p>
                </CardHeader>
                <CardContent className={cn("grid grid-cols-1 gap-4 px-4 pb-4 sm:gap-6 sm:px-6 sm:pb-6", !isShortTimeline(order.status) && "sm:grid-cols-2")}>
                  <div className="space-y-1">
                    <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Name</p>
                    <p className="text-sm font-medium break-words">{order.customerName}</p>
                  </div>
                  <div className="space-y-1">
                    <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Delivery location</p>
                    <p className="text-sm font-medium break-words">{order.customerCity ?? "-"}, {order.customerState ?? "-"}</p>
                  </div>
                </CardContent>
              </Card>

              <Card className={cn("flex flex-col border-border/80 shadow-sm", isShortTimeline(order.status) && "h-full")}>
                <CardHeader className="p-4 pb-3 sm:p-6 sm:pb-4">
                  <p className="text-lg font-semibold">{order.orderType?.toLowerCase() === "buy" ? "Purchase details" : "Rental details"}</p>
                </CardHeader>
                <CardContent className="flex flex-1 flex-col p-0">
                  <div
                    className="grid grid-cols-2 content-start gap-x-4 gap-y-4 px-4 pb-4 sm:gap-x-6 sm:px-6"
                  >
                  {order.orderType?.toLowerCase() === "buy" ? (
                    <>
                      <div className="space-y-1">
                        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Purchase date</p>
                        <p className="text-sm font-medium tabular-nums">{formatDetailDate(order.startDate)}</p>
                      </div>
                      <div className="space-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Order type</p>
                          {order.status === "bought_out" && (
                            <span className="rounded bg-fuchsia-100 px-1.5 py-0.5 text-[10px] font-bold text-fuchsia-800 dark:bg-fuchsia-900/40 dark:text-fuchsia-300">
                              BOUGHT OUT
                            </span>
                          )}
                        </div>
                        <p className="text-sm font-medium">{formatOrderTypeLabel(order.orderType)}</p>
                      </div>
                    </>
                  ) : (
                    <>
                      <div className="space-y-1">
                        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Start date</p>
                        <p className="text-sm font-medium tabular-nums">{formatDetailDate(order.startDate)}</p>
                      </div>
                      <div className="space-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">End date</p>
                          {order.isExtended && (
                            <span className="rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-bold text-amber-800 dark:bg-amber-900/40 dark:text-amber-300">
                              EXTENDED
                            </span>
                          )}
                        </div>
                        <p className="text-sm font-medium tabular-nums">{formatDetailDate(order.endDate)}</p>
                      </div>
                      <div className="space-y-1">
                        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Rental period</p>
                        <p className="text-sm font-medium leading-snug">
                          {order.rentalDurationLabel?.trim()
                            ? order.rentalDurationLabel
                            : (
                              <>
                                {order.rentalDays}{" "}
                                {order.rentalPeriodUnit === "week"
                                  ? order.rentalDays === 1
                                    ? "week"
                                    : "weeks"
                                  : order.rentalPeriodUnit === "month"
                                    ? order.rentalDays === 1
                                      ? "month"
                                      : "months"
                                    : order.rentalDays === 1
                                      ? "day"
                                      : "days"}
                              </>
                            )}
                        </p>
                        {order.rentalDurationLabel?.trim() && order.rentalDurationDays ? (
                          <p className="text-xs text-muted-foreground">
                            {order.rentalDurationDays} day{order.rentalDurationDays === 1 ? "" : "s"}
                          </p>
                        ) : null}
                      </div>
                      <div className="space-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Order type</p>
                          {order.status === "bought_out" && (
                            <span className="rounded bg-fuchsia-100 px-1.5 py-0.5 text-[10px] font-bold text-fuchsia-800 dark:bg-fuchsia-900/40 dark:text-fuchsia-300">
                              BOUGHT OUT
                            </span>
                          )}
                        </div>
                        <p className="text-sm font-medium">{formatOrderTypeLabel(order.orderType)}</p>
                      </div>
                    </>
                  )}
                  </div>
                  <div className="grid grid-cols-2 gap-3 border-t border-border/70 px-4 py-4 sm:px-6">
                    <div>
                      <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Quantity</p>
                      <p className="text-sm font-medium tabular-nums">{order.quantity}</p>
                    </div>
                    {order.orderType?.toLowerCase() !== "buy" ? (
                      <div>
                        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground sm:text-xs">Security deposit</p>
                        <p className="text-sm font-medium tabular-nums">₹{formatRupee(itemDeposit(order))}</p>
                      </div>
                    ) : null}
                  </div>
                  {orderShowsVendorPayout(order.status) ? (
                    <VendorPayoutBreakdown order={order} paidExtensions={continuations?.paidExtensions ?? []} />
                  ) : null}
                </CardContent>
              </Card>
            </div>
          </div>

          {vendorClaimLabel(order.returnSettlement) ? (
            <Card className="min-w-0 overflow-hidden border-border/80 shadow-sm">
              <CardHeader className="p-4 pb-2 sm:p-6 sm:pb-2">
                <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
                  <div className="min-w-0">
                    <p className="text-lg font-semibold">Your return claim</p>
                    <p className="mt-1 text-sm text-muted-foreground">
                      Sent with this product. You cannot change it.
                    </p>
                  </div>
                  <span
                    className={cn(
                      "w-fit shrink-0 rounded-full px-2.5 py-1 text-[11px] font-semibold",
                      order.returnSettlement?.status === "refunded" || order.returnSettlement?.status === "settled"
                        ? "bg-emerald-100 text-emerald-800 dark:bg-emerald-950/40 dark:text-emerald-200"
                        : "bg-amber-100 text-amber-900 dark:bg-amber-950/40 dark:text-amber-200",
                    )}
                  >
                    {order.returnSettlement?.status === "refunded" || order.returnSettlement?.status === "settled"
                      ? "Reviewed"
                      : "With BlinksMed"}
                  </span>
                </div>
              </CardHeader>
              <CardContent className={cn(
                "grid gap-4 p-4 pt-0 text-sm sm:p-6",
                order.returnSettlement?.damageReason && "lg:grid-cols-[minmax(220px,280px)_minmax(0,1fr)] lg:items-start",
              )}>
                <div className="flex items-center justify-between gap-3 rounded-lg bg-muted/50 px-3 py-2.5">
                  <p className="text-muted-foreground">Damage claim</p>
                  <p className="font-semibold tabular-nums">
                    ₹{formatInr(order.returnSettlement?.damageAmount ?? 0)}
                  </p>
                </div>
                {order.returnSettlement?.damageReason ? (
                  <div className="space-y-1">
                    <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">What you reported</p>
                    <p className="rounded-lg border border-border/70 px-3 py-2 leading-relaxed">
                      {order.returnSettlement.damageReason}
                    </p>
                  </div>
                ) : null}
                {damagePhotoUrls.length > 0 ? (
                  <div className="space-y-1.5 lg:col-span-2">
                    <p className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                      Damage photos · tap to enlarge
                    </p>
                    <div className="grid grid-cols-3 gap-2 sm:flex sm:flex-wrap">
                      {damagePhotoUrls.map((url, index) => (
                        <button
                          key={mediaObjectKey(url)}
                          type="button"
                          className="aspect-square w-full min-w-0 overflow-hidden rounded-lg bg-muted ring-1 ring-inset ring-black/[0.06] dark:ring-white/10 sm:aspect-auto sm:h-28 sm:w-28"
                          onClick={() => setDamagePreviewUrl(url)}
                          aria-label={`Damage photo ${index + 1}`}
                        >
                          <img src={url} alt="" className="h-full w-full object-cover" />
                        </button>
                      ))}
                    </div>
                  </div>
                ) : null}
              </CardContent>
            </Card>
          ) : null}

          {(order.assignedAssetTags && order.assignedAssetTags.length > 0) || canAssignOrderSerials(order.status) ? (
            <AssignedSerialNumbersCard
              tags={order.assignedAssetTags ?? []}
              onAdd={
                !(order.assignedAssetTags ?? []).some((t) => t.trim()) && canAssignOrderSerials(order.status)
                  ? openAssignSerialsDialog
                  : undefined
              }
              adding={updating}
            />
          ) : null}

          {/* Customer photo request — vendor uploads (hidden when no open request) */}
          {imageRequestLoading && !imageRequest ? (
            <Card className="border-border/80 shadow-sm">
              <CardContent className="p-4">
                <PageLoaderSlot className="min-h-[8rem] py-0" />
              </CardContent>
            </Card>
          ) : null}
          {imageRequest && (
            <>
              <Card className="border-border/80 shadow-sm border-amber-200/70 dark:border-amber-500/30">
                <CardHeader className="pb-3">
                  <div className="flex items-start gap-3">
                    <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                      <Images className="h-5 w-5" />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="text-lg font-semibold leading-tight">Customer photo request</p>
                        <Badge variant="secondary" className="font-normal tabular-nums">
                          {orderImages.length} photo{orderImages.length === 1 ? "" : "s"}
                          {photoOptions.length ? ` · ${photoOptions.length} options` : ""}
                        </Badge>
                        {orderImages.length === 0 ? (
                          <Badge className="border-0 bg-amber-100 text-amber-900 hover:bg-amber-100 dark:bg-amber-950/50 dark:text-amber-200">
                            Action needed
                          </Badge>
                        ) : null}
                      </div>
                      <p className="mt-1 text-sm font-semibold text-foreground">
                        {order.listingTitle}
                      </p>
                      <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
                        Upload up to {maxImagesPerOption} photos per option. The customer will select one option.
                        Add photos here — not in Admin chat.
                      </p>
                    </div>
                  </div>
                </CardHeader>
                <CardContent className="space-y-4 pt-0">
                  <input
                    ref={orderImageInputRef}
                    type="file"
                    accept="image/jpeg,image/png,image/webp"
                    multiple
                    className="hidden"
                    onChange={(e) => void handleOrderImagePick(e.target.files)}
                  />
                  {selectedPhotoOption ? (
                    <p className="flex items-center gap-2 text-sm text-muted-foreground">
                      <CheckCircle2 className="h-4 w-4 text-primary" />
                      Customer selected{" "}
                      <span className="font-semibold text-foreground">{selectedPhotoOption.label}</span>
                    </p>
                  ) : (
                    <p className="text-xs text-muted-foreground">
                      Waiting for the customer to select an option.
                    </p>
                  )}
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                  {photoOptions.map((option) => {
                    const photos = option.images ?? [];
                    const optionBusy = uploadingOrderImage && uploadOptionId === option.id;
                    const chosen = imageRequest.selectedOptionId === option.id;
                    return (
                      <div
                        key={option.id}
                        className={cn(
                          "space-y-2.5 rounded-xl border bg-card p-3 shadow-sm",
                          chosen
                            ? "border-primary/35 ring-1 ring-primary/15"
                            : "border-border/70",
                        )}
                      >
                        <div className="flex items-center gap-2">
                          <p className="min-w-0 flex-1 truncate text-sm font-semibold text-foreground">{option.label}</p>
                          {chosen ? (
                            <span className="shrink-0 rounded-full bg-primary/10 px-2 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-primary">
                              Chosen
                            </span>
                          ) : null}
                          <span className="shrink-0 text-[11px] tabular-nums text-muted-foreground">
                            {photos.length} of {maxImagesPerOption}
                          </span>
                        </div>
                        <div className="grid grid-cols-3 gap-2">
                          {Array.from({ length: maxImagesPerOption }).map((_, slot) => {
                            const photo = photoAtSlot(photos, slot);
                            const pendingUrl = pendingSlotPreviews[`${option.id}:${slot}`];
                            if (photo) {
                              return (
                                <div
                                  key={photo.id}
                                  className="group relative aspect-square w-full overflow-hidden rounded-xl bg-muted ring-1 ring-inset ring-black/[0.06] dark:ring-white/10"
                                >
                                  <button
                                    type="button"
                                    className="h-full w-full"
                                    onClick={() => setPreviewImageUrl(photo.fileUrl)}
                                    aria-label={photo.originalFileName || option.label}
                                  >
                                    <img
                                      src={orderPhotoTileUrl(photo)}
                                      alt={photo.originalFileName || option.label}
                                      loading="lazy"
                                      decoding="async"
                                      className="h-full w-full object-cover transition-transform duration-200 group-hover:scale-[1.03]"
                                      onError={retryOriginalOnImageError}
                                    />
                                  </button>
                                  {canUploadOrderImages && (
                                    <button
                                      type="button"
                                      className="absolute right-1.5 top-1.5 rounded-full bg-black/65 p-1 text-white shadow-sm backdrop-blur-sm"
                                      disabled={deletingOrderImageId === photo.id}
                                      onClick={() => void handleDeleteOrderImage(photo.id, option.id)}
                                      aria-label="Remove photo"
                                    >
                                      {deletingOrderImageId === photo.id ? (
                                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                                      ) : (
                                        <X className="h-3.5 w-3.5" />
                                      )}
                                    </button>
                                  )}
                                </div>
                              );
                            }
                            if (pendingUrl) {
                              return (
                                <div
                                  key={`${option.id}-pending-${slot}`}
                                  className="relative aspect-square w-full overflow-hidden rounded-xl bg-muted ring-1 ring-inset ring-black/[0.06] dark:ring-white/10"
                                >
                                  <img src={pendingUrl} alt="" className="h-full w-full object-cover" />
                                  <div className="absolute inset-0 flex items-center justify-center bg-black/30">
                                    <Loader2 className="h-5 w-5 animate-spin text-white" />
                                  </div>
                                </div>
                              );
                            }
                            if (canUploadOrderImages) {
                              return (
                                <VendorOptionAddSlot
                                  key={`${option.id}-add-${slot}`}
                                  busy={optionBusy && uploadSlotIndex === slot}
                                  disabled={uploadingOrderImage}
                                  onAdd={() => {
                                    orderImageUploadTargetRef.current = { optionId: option.id, slotIndex: slot };
                                    setUploadOptionId(option.id);
                                    setUploadSlotIndex(slot);
                                    orderImageInputRef.current?.click();
                                  }}
                                />
                              );
                            }
                            return <VendorOptionEmptySlot key={`${option.id}-empty-${slot}`} />;
                          })}
                        </div>
                        {canUploadOrderImages ? (
                          <TakePhotoButton
                            disabled={uploadingOrderImage}
                            onFile={(file) => {
                              orderImageUploadTargetRef.current = { optionId: option.id, slotIndex: 0 };
                              setUploadOptionId(option.id);
                              setUploadSlotIndex(0);
                              const transfer = new DataTransfer();
                              transfer.items.add(file);
                              void handleOrderImagePick(transfer.files);
                            }}
                          />
                        ) : null}
                        <OptionNoteField
                          optionLabel={option.label}
                          initial={option.description ?? ""}
                          maxLength={maxDescriptionLength}
                          disabled={!canUploadOrderImages}
                          saving={savingOptionId === option.id}
                          onSave={(value) => void handleSaveOptionDescription(option.id, value)}
                        />
                      </div>
                    );
                  })}
                  </div>
                  <p className="text-xs text-muted-foreground">
                    Up to {maxImagesPerOption} photos per option · JPEG, PNG, or WebP · max 5 MB · optional note up to {maxDescriptionLength} characters ·
                    cleared after delivery, cancel, or dispatch failure
                  </p>
                </CardContent>
              </Card>

              <Dialog open={!!previewImageUrl} onOpenChange={(open) => !open && setPreviewImageUrl(null)}>
                <DialogContent className="flex max-h-[min(92dvh,880px)] w-[calc(100vw-1rem)] max-w-[calc(100vw-1rem)] flex-col gap-0 overflow-hidden p-0 sm:max-w-3xl lg:max-w-4xl">
                  <DialogHeader className="border-b border-border px-4 py-3 pr-12">
                    <DialogTitle className="text-sm font-semibold">Photo preview</DialogTitle>
                  </DialogHeader>
                  {previewImageUrl ? (
                    <ZoomableImageStage
                      src={originalUrlFromThumb(previewImageUrl) ?? previewImageUrl}
                      alt="Order photo preview"
                      resetKey={previewImageUrl}
                    />
                  ) : null}
                </DialogContent>
              </Dialog>

              <AlertDialog
                open={!!clearDescriptionPrompt}
                onOpenChange={(open) => !open && setClearDescriptionPrompt(null)}
              >
                <AlertDialogContent>
                  <AlertDialogHeader>
                    <AlertDialogTitle>Clear the description too?</AlertDialogTitle>
                    <AlertDialogDescription>
                      You removed the photo from {clearDescriptionPrompt?.label ?? "this option"}.
                      That option still has a description. Do you want to clear it?
                    </AlertDialogDescription>
                  </AlertDialogHeader>
                  <AlertDialogFooter>
                    <AlertDialogCancel>Keep description</AlertDialogCancel>
                    <AlertDialogAction onClick={() => void handleClearOptionDescription()}>
                      Clear description
                    </AlertDialogAction>
                  </AlertDialogFooter>
                </AlertDialogContent>
              </AlertDialog>
            </>
          )}

          <OrderPrescriptionFilesCard files={prescriptionFiles} />

          <Dialog open={returnDialogOpen} onOpenChange={setReturnDialogOpen}>
            <DialogContent className="flex max-h-[min(92dvh,820px)] flex-col gap-0 overflow-hidden p-0 sm:max-w-md">
              <DialogHeader className="border-b border-border px-4 py-4 pr-12">
                <DialogTitle>Mark this product returned</DialogTitle>
              </DialogHeader>
              <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-4 py-4 text-sm">
                <p className="rounded-lg bg-muted/60 px-3 py-2.5 text-muted-foreground">
                  Security deposit on this product: ₹{formatInr((activeOrder ?? order)?.depositAmount ?? 0)}. Rent and fees stay with the order.
                </p>
                <div className="grid grid-cols-2 gap-2">
                  <Button
                    type="button"
                    variant={returnIssue ? "outline" : "default"}
                    className="h-auto whitespace-normal px-3 py-2.5"
                    onClick={() => setReturnIssue(false)}
                  >
                    Good condition
                  </Button>
                  <Button
                    type="button"
                    variant={returnIssue ? "default" : "outline"}
                    className="h-auto whitespace-normal px-3 py-2.5"
                    onClick={() => setReturnIssue(true)}
                  >
                    There is an issue
                  </Button>
                </div>
                {returnIssue ? (
                  <div className="space-y-4">
                    <div className="space-y-1.5">
                      <Label htmlFor="return-damage">Damage charge</Label>
                      <Input
                        id="return-damage"
                        inputMode="decimal"
                        value={returnDamage}
                        onChange={(event) => setReturnDamage(event.target.value)}
                        placeholder="Amount in ₹"
                      />
                      <p className="text-xs text-muted-foreground">
                        Cannot be more than this product&apos;s deposit.
                      </p>
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor="return-reason">What is wrong</Label>
                      <Textarea
                        id="return-reason"
                        value={returnReason}
                        maxLength={500}
                        rows={3}
                        onChange={(event) => setReturnReason(event.target.value)}
                        placeholder="Example: torn corner, stain, missing part"
                      />
                    </div>
                    <div className="space-y-2">
                      <div className="flex items-center justify-between gap-2">
                        <Label htmlFor="return-photos">Damage photos</Label>
                        <span className="text-xs tabular-nums text-muted-foreground">{returnPhotoPreviews.length} of 3</span>
                      </div>
                      <p className="text-xs text-muted-foreground">
                        Optional. JPG, PNG, or WebP, each under 5 MB. BlinksMed uses these to check the charge.
                      </p>
                      <input
                        ref={returnPhotoInputRef}
                        id="return-photos"
                        type="file"
                        accept="image/jpeg,image/png,image/webp"
                        multiple
                        className="hidden"
                        onChange={(event) => {
                          addReturnPhotos(event.target.files);
                          event.target.value = "";
                        }}
                      />
                      <div className="grid grid-cols-3 gap-2">
                        {returnPhotoPreviews.map((url, index) => (
                          <div key={url} className="relative aspect-square overflow-hidden rounded-lg bg-muted ring-1 ring-inset ring-black/[0.06]">
                            <img src={url} alt="" className="h-full w-full object-cover" />
                            <button
                              type="button"
                              className="absolute right-1.5 top-1.5 rounded-full bg-black/70 p-1 text-white"
                              onClick={() => removeReturnPhoto(index)}
                              aria-label={`Remove photo ${index + 1}`}
                            >
                              <X className="h-3.5 w-3.5" />
                            </button>
                          </div>
                        ))}
                        {returnPhotoPreviews.length < 3 ? (
                          <button
                            type="button"
                            className="flex aspect-square flex-col items-center justify-center gap-1 rounded-lg border border-dashed border-border bg-muted/30 text-xs font-medium text-muted-foreground hover:bg-muted/60"
                            onClick={() => returnPhotoInputRef.current?.click()}
                          >
                            <ImagePlus className="h-4 w-4" />
                            Add photo
                          </button>
                        ) : null}
                      </div>
                      {returnPhotoPreviews.length < 3 ? (
                        <TakePhotoButton
                          onFile={(file) => addReturnPhotos([file])}
                        />
                      ) : null}
                    </div>
                  </div>
                ) : (
                  <p className="text-muted-foreground">No damage charge. BlinksMed refunds the full deposit for this product.</p>
                )}
              </div>
              <DialogFooter className="mt-0 border-t border-border px-4 py-3">
                <Button type="button" variant="outline" onClick={() => setReturnDialogOpen(false)}>
                  Cancel
                </Button>
                <Button
                  type="button"
                  disabled={updating}
                  onClick={() => {
                    const deposit = (activeOrder ?? order)?.depositAmount ?? 0;
                    if (!returnIssue) {
                      void handleStatusChange("returned", { damageAmount: 0 });
                      return;
                    }
                    const amount = Number(returnDamage);
                    if (!Number.isFinite(amount) || amount <= 0) {
                      toast.error("Enter the damage charge.");
                      return;
                    }
                    if (amount > deposit + 0.001) {
                      toast.error(`Damage charge cannot be more than this product's deposit of ₹${formatInr(deposit)}.`);
                      return;
                    }
                    if (!returnReason.trim()) {
                      toast.error("Add a short reason for the damage charge.");
                      return;
                    }
                    void handleStatusChange("returned", {
                      damageAmount: Math.round(amount * 100) / 100,
                      damageReason: returnReason.trim(),
                    });
                  }}
                >
                  {updating ? "Saving…" : "Mark returned"}
                </Button>
              </DialogFooter>
            </DialogContent>
          </Dialog>

          <Dialog open={!!damagePreviewUrl} onOpenChange={(open) => !open && setDamagePreviewUrl(null)}>
            <DialogContent className="flex max-h-[min(92dvh,880px)] w-[calc(100vw-1rem)] max-w-[calc(100vw-1rem)] flex-col gap-0 overflow-hidden p-0 sm:max-w-3xl">
              <DialogHeader className="border-b border-border px-4 py-3 pr-12">
                <DialogTitle className="text-sm font-semibold">Damage photo</DialogTitle>
              </DialogHeader>
              {damagePreviewUrl ? (
                <ZoomableImageStage src={damagePreviewUrl} alt="Damage photo" resetKey={damagePreviewUrl} />
              ) : null}
            </DialogContent>
          </Dialog>

          {(canMarkTransit || canMarkActive || canMarkReturned || canCancel) ? (
          <Card className="mb-[max(4.5rem,env(safe-area-inset-bottom))] border-border/80 shadow-sm sm:mb-0">
            <CardContent className="grid grid-cols-2 gap-2 p-3 sm:grid-cols-4 sm:p-4">
              <Button
                variant="outline"
                className="h-11 w-full px-2 text-xs sm:h-10 sm:px-3 sm:text-sm disabled:opacity-100 disabled:border-border disabled:bg-muted/60 disabled:text-foreground/70"
                disabled={!canMarkTransit || actionsLocked}
                onClick={() => void handleStatusChange("in_transit")}
              >
                Mark In Transit
              </Button>
              <Button
                variant="outline"
                className="h-11 w-full px-2 text-xs sm:h-10 sm:px-3 sm:text-sm disabled:opacity-100 disabled:border-border disabled:bg-muted/60 disabled:text-foreground/70"
                disabled={!canMarkActive || actionsLocked}
                onClick={() => void handleStatusChange("active")}
              >
                Mark Delivered
              </Button>
              <Button
                variant="outline"
                className="h-11 w-full px-2 text-xs sm:h-10 sm:px-3 sm:text-sm disabled:opacity-100 disabled:border-border disabled:bg-muted/60 disabled:text-foreground/70"
                disabled={!canMarkReturned || actionsLocked}
                onClick={() => {
                  resetReturnForm();
                  setReturnDialogOpen(true);
                }}
              >
                Mark Returned
              </Button>
              <Button
                variant="destructive"
                className="h-11 w-full px-2 text-xs sm:h-10 sm:px-3 sm:text-sm disabled:opacity-100 disabled:bg-destructive/40 disabled:text-destructive-foreground"
                disabled={!canCancel || actionsLocked}
                onClick={() => void handleCancel()}
              >
                Cancel & Reassign
              </Button>
            </CardContent>
          </Card>
          ) : null}
        </>
      )}

      <Dialog open={dispatchDialogOpen} onOpenChange={handleDispatchDialogChange}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{serialDialogMode === "assign" ? "Add serial numbers" : "Dispatch Details"}</DialogTitle>
            {activeOrder ? (
              <p className="text-xs text-muted-foreground pt-1">{activeOrder.listingTitle}</p>
            ) : null}
          </DialogHeader>
          <div className="space-y-4 py-4">
            {(activeOrder?.assignedAssetTags ?? []).filter((t) => t.trim() !== "").length > 0 ? (
              <>
                <p className="text-sm text-muted-foreground">
                  These serial numbers are already assigned to this item. Review them and confirm dispatch.
                </p>
                <AssignedSerialNumbersList tags={activeOrder?.assignedAssetTags ?? []} />
              </>
            ) : (
              <>
                <p className="text-sm text-muted-foreground">
                  {serialDialogMode === "assign"
                    ? `Enter serial numbers for ${activeOrder?.quantity ?? 1} ${(activeOrder?.quantity ?? 1) === 1 ? "item" : "items"}. Pick from registered stock or type a new one.`
                    : `Enter serial numbers or asset tags for ${activeOrder?.quantity ?? 1} ${(activeOrder?.quantity ?? 1) === 1 ? "item" : "items"} being dispatched. Optional — pick from this product's registered stock or type new ones.`}
                </p>
                {loadingAssets ? (
                  <p className="text-sm">Loading available stock for this product...</p>
                ) : (
                  <div className="space-y-3">
                    {availableAssets.length > 0 ? (
                      <p className="text-xs font-medium text-primary">
                        {countRemainingAssets(availableAssets, dispatchAssetTags)} of {availableAssets.length}{" "}
                        serial number(s) still available for {activeOrder?.listingTitle}
                      </p>
                    ) : (
                      <p className="text-xs text-muted-foreground">
                        No pre-registered stock for this product. You can type a serial or batch number
                        {serialDialogMode === "assign" ? "." : ", or leave blank."}
                      </p>
                    )}
                    {dispatchAssetTags.map((tag, idx) => {
                      const query = tag.trim().toLowerCase();
                      const usedTags = getUsedAssetTags(dispatchAssetTags, idx);
                      const matchingAssets = filterAvailableAssets(availableAssets, usedTags, query);
                      const isOpen = openDropdowns[idx] && matchingAssets.length > 0;

                      return (
                        <div key={`${activeOrder?.orderId ?? "dispatch"}-${idx}`} className="space-y-1.5 relative">
                          <Label>
                            Item {idx + 1} Serial Number{serialDialogMode === "assign" ? "" : " (Optional)"}
                          </Label>
                          <Input
                            placeholder={
                              availableAssets.length > 0
                                ? "Enter or select serial number..."
                                : serialDialogMode === "assign"
                                  ? "Enter serial or batch number..."
                                  : "Enter serial or batch number (optional)..."
                            }
                            value={tag}
                            onChange={(e) => {
                              const newTags = [...dispatchAssetTags];
                              newTags[idx] = e.target.value;
                              setDispatchAssetTags(newTags);
                              setOpenDropdowns({ ...openDropdowns, [idx]: true });
                            }}
                            onFocus={() => {
                              if (availableAssets.length > 0) {
                                setOpenDropdowns({ ...openDropdowns, [idx]: true });
                              }
                            }}
                            onBlur={() => setTimeout(() => setOpenDropdowns({ ...openDropdowns, [idx]: false }), 150)}
                          />
                          {isOpen ? (
                            <div className="absolute top-full left-0 z-[100] mt-1 w-full max-h-48 overflow-y-auto rounded-md border bg-popover p-1 text-popover-foreground shadow-md outline-none">
                              {matchingAssets.map((a) => (
                                <div
                                  key={a.id}
                                  className="relative flex cursor-pointer select-none items-center rounded-sm px-2 py-1.5 text-sm outline-none hover:bg-accent hover:text-accent-foreground"
                                  onMouseDown={(e) => e.preventDefault()}
                                  onClick={() => {
                                    const newTags = [...dispatchAssetTags];
                                    newTags[idx] = a.assetTag;
                                    setDispatchAssetTags(newTags);
                                    setOpenDropdowns({ ...openDropdowns, [idx]: false });
                                  }}
                                >
                                  {a.assetTag}
                                  {a.variantLabel ? (
                                    <span className="ml-2 text-xs text-muted-foreground">{a.variantLabel}</span>
                                  ) : null}
                                </div>
                              ))}
                            </div>
                          ) : openDropdowns[idx] && availableAssets.length > 0 && usedTags.size > 0 ? (
                            <p className="text-xs text-muted-foreground">
                              All remaining serial numbers are already assigned to other items.
                            </p>
                          ) : null}
                        </div>
                      );
                    })}
                  </div>
                )}
              </>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setDispatchDialogOpen(false)}>Cancel</Button>
            <Button
              onClick={() =>
                serialDialogMode === "assign" ? void handleAssignSerials() : void handleStatusChange("in_transit")
              }
              disabled={updating || loadingAssets}
            >
              {serialDialogMode === "assign" ? "Save serial numbers" : "Confirm Dispatch"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

    </div>
  );
};

export default VendorOrderDetail;
