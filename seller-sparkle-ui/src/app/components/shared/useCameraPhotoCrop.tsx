import { useCallback, useRef, useState } from "react";
import { CameraCropDialog } from "@/app/components/shared/CameraCropDialog";

/** Opens the crop screen for a camera photo. Cancel resolves to null. */
export function useCameraPhotoCrop() {
  const [file, setFile] = useState<File | null>(null);
  const resolverRef = useRef<((next: File | null) => void) | null>(null);

  const finish = useCallback((next: File | null) => {
    resolverRef.current?.(next);
    resolverRef.current = null;
    setFile(null);
  }, []);

  const cropCameraPhoto = useCallback((next: File) => {
    resolverRef.current?.(null);
    return new Promise<File | null>((resolve) => {
      resolverRef.current = resolve;
      setFile(next);
    });
  }, []);

  const cropDialog = (
    <CameraCropDialog
      file={file}
      onCancel={() => finish(null)}
      onConfirm={(cropped) => finish(cropped)}
    />
  );

  return { cropCameraPhoto, cropDialog };
}
