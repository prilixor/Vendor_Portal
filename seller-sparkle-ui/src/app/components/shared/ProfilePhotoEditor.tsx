import { useRef, useState } from "react";
import { Camera, Trash2 } from "lucide-react";
import { Avatar, AvatarFallback, AvatarImage } from "@/app/components/ui/avatar";
import { Button } from "@/app/components/ui/button";
import { TakePhotoButton } from "@/app/components/shared/TakePhotoButton";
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
  const [busy, setBusy] = useState(false);
  const hasPhoto = !!photoUrl?.trim();

  const pickFile = () => {
    if (disabled || busy) return;
    inputRef.current?.click();
  };

  const handleFile = async (file: File | undefined) => {
    if (!file) return;
    if (!ALLOWED_TYPES.has(file.type) && !/\.(jpe?g|png|webp)$/i.test(file.name)) {
      toast.error("Only JPEG, PNG, or WebP photos are allowed.");
      return;
    }
    if (file.size > MAX_BYTES) {
      toast.error("Photo must be at most 5 MB.");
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
    }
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
    }
  };

  return (
    <div className="mb-5 flex flex-col gap-4 sm:flex-row sm:items-center">
      <button
        type="button"
        onClick={pickFile}
        disabled={disabled || busy}
        className="relative mx-auto h-20 w-20 shrink-0 overflow-hidden rounded-full border border-border/70 bg-muted sm:mx-0"
        aria-label={hasPhoto ? "Change profile photo" : "Upload profile photo"}
      >
        <Avatar key={hasPhoto ? photoUrl : "no-photo"} className="h-20 w-20">
          {hasPhoto ? <AvatarImage src={photoUrl!} alt="Profile photo" className="object-cover" /> : null}
          <AvatarFallback delayMs={0} className="bg-gradient-primary text-lg font-semibold text-primary-foreground">
            {initials}
          </AvatarFallback>
        </Avatar>
      </button>
      <div className="min-w-0 w-full space-y-2 sm:w-auto">
        <div className="text-center sm:text-left">
          <p className="text-sm font-medium">Profile photo</p>
          <p className="text-xs text-muted-foreground">Optional. JPEG, PNG, or WebP up to 5 MB.</p>
        </div>
        <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="w-full sm:w-auto"
            onClick={pickFile}
            disabled={disabled || busy}
          >
            <Camera className="h-4 w-4" />
            {busy ? "Saving…" : hasPhoto ? "Change photo" : "Upload photo"}
          </Button>
          <TakePhotoButton
            capture="user"
            className="w-full sm:w-auto"
            disabled={disabled || busy}
            onFile={(file) => void handleFile(file)}
          />
          {hasPhoto ? (
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="w-full text-destructive hover:text-destructive sm:w-auto"
              onClick={() => void handleRemove()}
              disabled={disabled || busy}
            >
              <Trash2 className="h-4 w-4" />
              Remove photo
            </Button>
          ) : null}
        </div>
      </div>
      <input
        ref={inputRef}
        type="file"
        accept="image/jpeg,image/png,image/webp,.jpg,.jpeg,.png,.webp"
        className="hidden"
        onChange={(e) => void handleFile(e.target.files?.[0])}
      />
    </div>
  );
}
