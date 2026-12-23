import { useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { Button } from "@/app/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/app/components/ui/dialog";
import {
  CROP_ASPECTS,
  applyCropDrag,
  cropAspectValue,
  cropImageFile,
  initialCropRect,
  type CropAspectId,
  type CropHandle,
  type CropRect,
} from "@/app/helpers/cameraCrop";
import { cn } from "@/app/helpers/utils";
import { toast } from "sonner";

type CameraCropDialogProps = {
  file: File | null;
  onCancel: () => void;
  onConfirm: (file: File) => void;
};

type LoadedPhoto = {
  url: string;
  width: number;
  height: number;
};

const HANDLES: CropHandle[] = ["nw", "ne", "sw", "se"];

export function CameraCropDialog({ file, onCancel, onConfirm }: CameraCropDialogProps) {
  const stageRef = useRef<HTMLDivElement>(null);
  const dragRef = useRef<{
    handle: CropHandle;
    startX: number;
    startY: number;
    startCrop: CropRect;
  } | null>(null);
  const [photo, setPhoto] = useState<LoadedPhoto | null>(null);
  const [aspect, setAspect] = useState<CropAspectId>("original");
  const [crop, setCrop] = useState<CropRect | null>(null);
  const [stageSize, setStageSize] = useState({ width: 0, height: 0 });
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!file) {
      setPhoto(null);
      setCrop(null);
      setAspect("original");
      setSaving(false);
      return;
    }

    let cancelled = false;
    let url = "";

    const openPhoto = async () => {
      try {
        const bitmap = await createImageBitmap(file, { imageOrientation: "from-image" }).catch(() =>
          createImageBitmap(file),
        );
        const canvas = document.createElement("canvas");
        canvas.width = bitmap.width;
        canvas.height = bitmap.height;
        const context = canvas.getContext("2d");
        if (!context) throw new Error("Could not open that photo for cropping.");
        context.drawImage(bitmap, 0, 0);
        bitmap.close();
        const blob = await new Promise<Blob>((resolve, reject) => {
          canvas.toBlob(
            (result) => (result ? resolve(result) : reject(new Error("Could not open that photo for cropping."))),
            "image/jpeg",
            0.92,
          );
        });
        const nextUrl = URL.createObjectURL(blob);
        if (cancelled) {
          URL.revokeObjectURL(nextUrl);
          return;
        }
        url = nextUrl;
        setPhoto({ url, width: canvas.width, height: canvas.height });
        setAspect("original");
        setCrop(initialCropRect(canvas.width, canvas.height, null));
      } catch {
        if (cancelled) return;
        toast.error("Could not open that photo for cropping.");
        onCancel();
      }
    };

    void openPhoto();

    return () => {
      cancelled = true;
      if (url) URL.revokeObjectURL(url);
    };
  }, [file, onCancel]);

  useEffect(() => {
    const stage = stageRef.current;
    if (!stage) return;
    const update = () => {
      setStageSize({ width: stage.clientWidth, height: stage.clientHeight });
    };
    update();
    const observer = new ResizeObserver(update);
    observer.observe(stage);
    return () => observer.disconnect();
  }, [photo]);

  const layout = useMemo(() => {
    if (!photo || stageSize.width <= 0 || stageSize.height <= 0) return null;
    const scale = Math.min(stageSize.width / photo.width, stageSize.height / photo.height);
    const width = photo.width * scale;
    const height = photo.height * scale;
    return {
      scale,
      width,
      height,
      left: (stageSize.width - width) / 2,
      top: (stageSize.height - height) / 2,
    };
  }, [photo, stageSize]);

  const chooseAspect = (next: CropAspectId) => {
    if (!photo) return;
    setAspect(next);
    setCrop(initialCropRect(photo.width, photo.height, cropAspectValue(next)));
  };

  useEffect(() => {
    const onMove = (event: PointerEvent) => {
      const drag = dragRef.current;
      if (!drag || !photo || !layout) return;
      const dx = (event.clientX - drag.startX) / layout.scale;
      const dy = (event.clientY - drag.startY) / layout.scale;
      setCrop(
        applyCropDrag(
          drag.startCrop,
          drag.handle,
          dx,
          dy,
          photo.width,
          photo.height,
          cropAspectValue(aspect),
        ),
      );
    };
    const onUp = () => {
      dragRef.current = null;
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onUp);
    return () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("pointercancel", onUp);
    };
  }, [aspect, layout, photo]);

  const onPointerDown = (handle: CropHandle, event: ReactPointerEvent<HTMLElement>) => {
    if (!crop) return;
    event.preventDefault();
    event.stopPropagation();
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Some browsers reject capture for the current pointer; window move events still update the crop.
    }
    dragRef.current = {
      handle,
      startX: event.clientX,
      startY: event.clientY,
      startCrop: crop,
    };
  };

  const confirm = async () => {
    if (!file || !crop || saving) return;
    setSaving(true);
    try {
      onConfirm(await cropImageFile(file, crop));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not crop photo.");
      setSaving(false);
    }
  };

  return (
    <Dialog open={!!file} onOpenChange={(open) => { if (!open && !saving) onCancel(); }}>
      <DialogContent
        hideCloseButton
        className="flex h-[100dvh] max-h-[100dvh] w-screen max-w-none flex-col gap-3 rounded-none p-3 sm:h-[min(92dvh,760px)] sm:max-h-[92dvh] sm:w-[min(96vw,560px)] sm:max-w-[560px] sm:rounded-lg sm:p-4"
        onPointerDownOutside={(event) => event.preventDefault()}
        onEscapeKeyDown={(event) => {
          if (saving) event.preventDefault();
        }}
      >
        <DialogHeader className="pr-0">
          <DialogTitle>Crop photo</DialogTitle>
          <DialogDescription>Drag the frame to keep the part you want, then use the photo.</DialogDescription>
        </DialogHeader>

        <div
          ref={stageRef}
          className="relative min-h-0 flex-1 touch-none overflow-hidden rounded-lg bg-black"
        >
          {photo && layout && crop ? (
            <>
              <img
                src={photo.url}
                alt="Photo to crop"
                draggable={false}
                className="pointer-events-none absolute max-w-none select-none"
                style={{
                  left: layout.left,
                  top: layout.top,
                  width: layout.width,
                  height: layout.height,
                }}
              />
              <div
                className="absolute border-2 border-white shadow-[0_0_0_9999px_rgba(0,0,0,0.55)]"
                style={{
                  left: layout.left + crop.x * layout.scale,
                  top: layout.top + crop.y * layout.scale,
                  width: crop.width * layout.scale,
                  height: crop.height * layout.scale,
                }}
                onPointerDown={(event) => onPointerDown("move", event)}
              >
                <div className="pointer-events-none absolute inset-0 grid grid-cols-3 grid-rows-3">
                  {Array.from({ length: 9 }).map((_, index) => (
                    <div key={index} className="border border-white/35" />
                  ))}
                </div>
                {HANDLES.map((handle) => (
                  <button
                    key={handle}
                    type="button"
                    aria-label={`Resize crop ${handle}`}
                    className={cn(
                      "absolute h-6 w-6 rounded-full border-2 border-white bg-primary",
                      handle.includes("n") ? "top-1" : "bottom-1",
                      handle.includes("w") ? "left-1" : "right-1",
                    )}
                    onPointerDown={(event) => onPointerDown(handle, event)}
                  />
                ))}
              </div>
            </>
          ) : (
            <div className="flex h-full items-center justify-center text-sm text-white/80">Opening photo…</div>
          )}
        </div>

        <div className="flex flex-wrap gap-2">
          {CROP_ASPECTS.map((option) => (
            <Button
              key={option.id}
              type="button"
              size="sm"
              variant={aspect === option.id ? "default" : "outline"}
              className="flex-1"
              disabled={!photo || saving}
              onClick={() => chooseAspect(option.id)}
            >
              {option.label}
            </Button>
          ))}
        </div>

        <DialogFooter className="mt-0 grid grid-cols-2 gap-2 sm:flex">
          <Button type="button" variant="outline" className="w-full" disabled={saving} onClick={onCancel}>
            Cancel
          </Button>
          <Button type="button" className="w-full" disabled={!crop || saving} onClick={() => void confirm()}>
            {saving ? "Saving…" : "Use photo"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
