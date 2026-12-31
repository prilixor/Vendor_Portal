import { useRef, useState } from "react";
import { Camera, ImagePlus, Trash2 } from "lucide-react";
import { Avatar, AvatarFallback, AvatarImage } from "@/app/components/ui/avatar";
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
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/app/components/ui/sheet";
import { useCameraPhotoCrop } from "@/app/components/shared/useCameraPhotoCrop";
import { useHandheldBrowser } from "@/app/helpers/handheldCamera";
import { toast } from "sonner";

const MAX_BYTES = 5 * 1024 * 1024;
const ALLOWED_TYPES = new Set(["image/jpeg", "image/jpg", "image/png", "image/webp"]);

type ProfilePhotoEditorProps = {
  photoUrl?: string | null;
  initials: string;
  disabled?: boolean;
  onUpload: (file: File) => Promise<void>;
  onRemove: () => Promise<void>;
};

export function ProfilePhotoEditor({
  photoUrl,
  initials,
  disabled,
  onUpload,
  onRemove,
}: ProfilePhotoEditorProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const cameraRef = useRef<HTMLInputElement>(null);
  const handheld = useHandheldBrowser();
  const { cropCameraPhoto, cropDialog } = useCameraPhotoCrop();
  const [busy, setBusy] = useState(false);
  const [confirmRemove, setConfirmRemove] = useState(false);
  const [sourceOpen, setSourceOpen] = useState(false);
  const hasPhoto = !!photoUrl?.trim();

  const openGallery = () => {
    if (disabled || busy) return;
    inputRef.current?.click();
  };

  const openCamera = () => {
    if (disabled || busy) return;
    cameraRef.current?.click();
  };

  const pickFile = () => {
    if (disabled || busy) return;
    if (handheld) {
      setSourceOpen(true);
      return;
    }
    openGallery();
  };

  const chooseGallery = () => {
    setSourceOpen(false);
    window.setTimeout(() => openGallery(), 80);
  };

  const chooseCamera = () => {
    setSourceOpen(false);
    window.setTimeout(() => openCamera(), 80);
  };

  const handleFile = async (file: File | undefined) => {
    if (!file) return;
    if (!ALLOWED_TYPES.has(file.type) && !/\.(jpe?g|png|webp)$/i.test(file.name)) {
      toast.error("Only JPEG, PNG, or WebP photos are allowed.");
      if (inputRef.current) inputRef.current.value = "";
      if (cameraRef.current) cameraRef.current.value = "";
      return;
    }
    if (file.size > MAX_BYTES) {
      toast.error("Photo must be at most 5 MB.");
      if (inputRef.current) inputRef.current.value = "";
      if (cameraRef.current) cameraRef.current.value = "";
      return;
    }
    setBusy(true);
    try {
      await onUpload(file);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed to upload photo.");
    } finally {
      setBusy(false);
      if (inputRef.current) inputRef.current.value = "";
      if (cameraRef.current) cameraRef.current.value = "";
    }
  };

  const handleCameraFile = async (file: File | undefined) => {
    if (!file) return;
    const cropped = await cropCameraPhoto(file);
    if (cameraRef.current) cameraRef.current.value = "";
    if (cropped) await handleFile(cropped);
  };

  const handleRemove = async () => {
    if (!hasPhoto || disabled || busy) return;
    setBusy(true);
    try {
      await onRemove();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed to remove photo.");
    } finally {
      setBusy(false);
      setConfirmRemove(false);
    }
  };

  return (
    <div className="mb-5 flex flex-col gap-4 sm:flex-row sm:items-center">
      <div className="relative mx-auto h-20 w-20 shrink-0 sm:mx-0">
        <button
          type="button"
          onClick={pickFile}
          disabled={disabled || busy}
          className="relative h-20 w-20 overflow-hidden rounded-full border border-border/70 bg-muted"
          aria-label={hasPhoto ? "Change profile photo" : "Upload profile photo"}
        >
          <Avatar key={hasPhoto ? photoUrl : "no-photo"} className="h-20 w-20">
            {hasPhoto ? <AvatarImage src={photoUrl!} alt="Profile photo" className="object-cover" /> : null}
            <AvatarFallback delayMs={0} className="bg-gradient-primary text-lg font-semibold text-primary-foreground">
              {initials}
            </AvatarFallback>
          </Avatar>
        </button>
        <button
          type="button"
          onClick={pickFile}
          disabled={disabled || busy}
          className="absolute -bottom-0.5 -right-0.5 flex h-7 w-7 items-center justify-center rounded-full border border-border bg-background text-primary shadow-sm hover:bg-muted disabled:opacity-50"
          aria-label={hasPhoto ? "Change photo" : "Upload photo"}
          title={hasPhoto ? "Change photo" : "Upload photo"}
        >
          <Camera className="h-3.5 w-3.5" />
        </button>
        {hasPhoto ? (
          <button
            type="button"
            onClick={() => {
              if (disabled || busy) return;
              setConfirmRemove(true);
            }}
            disabled={disabled || busy}
            className="absolute -bottom-0.5 -left-0.5 flex h-7 w-7 items-center justify-center rounded-full border border-border bg-background text-destructive shadow-sm hover:bg-muted disabled:opacity-50"
            aria-label="Remove photo"
            title="Remove photo"
          >
            <Trash2 className="h-3.5 w-3.5" />
          </button>
        ) : null}
      </div>
      <div className="min-w-0 w-full space-y-2 sm:w-auto">
        <div className="text-center sm:text-left">
          <p className="text-sm font-medium">Profile photo</p>
          <p className="text-xs text-muted-foreground">
            {busy ? "Saving…" : "Optional. JPEG, PNG, or WebP up to 5 MB."}
          </p>
        </div>
      </div>
      <input
        ref={inputRef}
        type="file"
        accept="image/jpeg,image/png,image/webp,.jpg,.jpeg,.png,.webp"
        className="hidden"
        onChange={(e) => void handleFile(e.target.files?.[0])}
      />
      <input
        ref={cameraRef}
        type="file"
        accept="image/*"
        capture="user"
        className="hidden"
        onChange={(e) => void handleCameraFile(e.target.files?.[0])}
      />
      {cropDialog}
      <Sheet open={sourceOpen} onOpenChange={setSourceOpen}>
        <SheetContent side="bottom" className="z-[70] rounded-t-2xl px-4 pb-6 pt-5">
          <SheetHeader className="text-left">
            <SheetTitle>Add photo</SheetTitle>
            <SheetDescription>Take a new photo or choose from your gallery.</SheetDescription>
          </SheetHeader>
          <div className="mt-4 grid gap-2">
            <button
              type="button"
              onClick={chooseCamera}
              disabled={disabled || busy}
              className="flex w-full items-start gap-3 rounded-xl border border-border/70 bg-background px-3 py-3 text-left hover:bg-muted disabled:opacity-50"
            >
              <span className="mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
                <Camera className="h-4 w-4" />
              </span>
              <span>
                <span className="block text-sm font-medium">Take photo</span>
                <span className="block text-xs text-muted-foreground">Open the camera, then crop the photo</span>
              </span>
            </button>
            <button
              type="button"
              onClick={chooseGallery}
              disabled={disabled || busy}
              className="flex w-full items-start gap-3 rounded-xl border border-border/70 bg-background px-3 py-3 text-left hover:bg-muted disabled:opacity-50"
            >
              <span className="mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
                <ImagePlus className="h-4 w-4" />
              </span>
              <span>
                <span className="block text-sm font-medium">Choose from gallery</span>
                <span className="block text-xs text-muted-foreground">Select an existing photo</span>
              </span>
            </button>
          </div>
        </SheetContent>
      </Sheet>
      <AlertDialog open={confirmRemove} onOpenChange={setConfirmRemove}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Remove profile photo?</AlertDialogTitle>
            <AlertDialogDescription>Your profile photo will be removed.</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={busy}>Cancel</AlertDialogCancel>
            <AlertDialogAction
              className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
              disabled={busy}
              onClick={(event) => {
                event.preventDefault();
                void handleRemove();
              }}
            >
              Remove
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}