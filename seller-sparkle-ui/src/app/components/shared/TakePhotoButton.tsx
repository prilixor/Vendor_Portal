import { useRef } from "react";
import { Camera } from "lucide-react";
import { Button } from "@/app/components/ui/button";
import { useCameraPhotoCrop } from "@/app/components/shared/useCameraPhotoCrop";
import { useHandheldBrowser } from "@/app/helpers/handheldCamera";

type TakePhotoButtonProps = {
  onFile: (file: File) => void;
  disabled?: boolean;
  capture?: "user" | "environment";
  className?: string;
  size?: "sm" | "default";
  label?: string;
};

/** Visible camera action for tablet and phone browsers. Hidden on a laptop. */
export function TakePhotoButton({
  onFile,
  disabled,
  capture = "environment",
  className,
  size = "sm",
  label = "Take photo",
}: TakePhotoButtonProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const handheld = useHandheldBrowser();
  const { cropCameraPhoto, cropDialog } = useCameraPhotoCrop();
  if (!handheld) return null;

  return (
    <>
      <Button
        type="button"
        variant="outline"
        size={size}
        className={className}
        disabled={disabled}
        onClick={() => inputRef.current?.click()}
      >
        <Camera className="h-4 w-4" />
        {label}
      </Button>
      <input
        ref={inputRef}
        type="file"
        accept="image/*"
        capture={capture}
        className="hidden"
        disabled={disabled}
        onChange={(event) => {
          const file = event.target.files?.[0];
          event.target.value = "";
          if (!file) return;
          void cropCameraPhoto(file).then((cropped) => {
            if (cropped) onFile(cropped);
          });
        }}
      />
      {cropDialog}
    </>
  );
}
