export type CropAspectId = "original" | "square" | "4:3" | "3:2" | "16:9";

export type CropRect = {
  x: number;
  y: number;
  width: number;
  height: number;
};

export type CropHandle = "move" | "nw" | "ne" | "sw" | "se";

export const CROP_ASPECTS: { id: CropAspectId; label: string }[] = [
  { id: "original", label: "Original" },
  { id: "square", label: "Square" },
  { id: "4:3", label: "4:3" },
  { id: "3:2", label: "3:2" },
  { id: "16:9", label: "16:9" },
];

const MAX_OUTPUT_SIDE = 2048;
const JPEG_QUALITY = 0.9;

export function cropAspectValue(aspect: CropAspectId): number | null {
  switch (aspect) {
    case "square":
      return 1;
    case "4:3":
      return 4 / 3;
    case "3:2":
      return 3 / 2;
    case "16:9":
      return 16 / 9;
    default:
      return null;
  }
}

export function minCropSize(imageWidth: number, imageHeight: number): number {
  return Math.max(24, Math.round(Math.min(imageWidth, imageHeight) * 0.08));
}

export function initialCropRect(
  imageWidth: number,
  imageHeight: number,
  aspect: number | null,
): CropRect {
  if (!aspect || imageWidth <= 0 || imageHeight <= 0) {
    return { x: 0, y: 0, width: imageWidth, height: imageHeight };
  }

  let width = imageWidth;
  let height = width / aspect;
  if (height > imageHeight) {
    height = imageHeight;
    width = height * aspect;
  }

  return {
    x: (imageWidth - width) / 2,
    y: (imageHeight - height) / 2,
    width,
    height,
  };
}

export function clampCropRect(
  rect: CropRect,
  imageWidth: number,
  imageHeight: number,
  aspect: number | null,
  minSize = minCropSize(imageWidth, imageHeight),
): CropRect {
  let width = Math.max(minSize, rect.width);
  let height = Math.max(minSize, rect.height);

  if (aspect) {
    if (width / height > aspect) width = height * aspect;
    else height = width / aspect;
    if (width > imageWidth) {
      width = imageWidth;
      height = width / aspect;
    }
    if (height > imageHeight) {
      height = imageHeight;
      width = height * aspect;
    }
  } else {
    width = Math.min(width, imageWidth);
    height = Math.min(height, imageHeight);
  }

  const x = Math.min(Math.max(0, rect.x), Math.max(0, imageWidth - width));
  const y = Math.min(Math.max(0, rect.y), Math.max(0, imageHeight - height));
  return { x, y, width, height };
}

export function applyCropDrag(
  start: CropRect,
  handle: CropHandle,
  dx: number,
  dy: number,
  imageWidth: number,
  imageHeight: number,
  aspect: number | null,
  minSize = minCropSize(imageWidth, imageHeight),
): CropRect {
  if (handle === "move") {
    return clampCropRect(
      { ...start, x: start.x + dx, y: start.y + dy },
      imageWidth,
      imageHeight,
      aspect,
      minSize,
    );
  }

  const right = start.x + start.width;
  const bottom = start.y + start.height;
  let next: CropRect = { ...start };

  if (handle === "se") {
    next.width = start.width + dx;
    next.height = start.height + dy;
  } else if (handle === "sw") {
    next.x = start.x + dx;
    next.width = start.width - dx;
    next.height = start.height + dy;
  } else if (handle === "ne") {
    next.y = start.y + dy;
    next.width = start.width + dx;
    next.height = start.height - dy;
  } else {
    next.x = start.x + dx;
    next.y = start.y + dy;
    next.width = start.width - dx;
    next.height = start.height - dy;
  }

  if (aspect) {
    if (handle === "se" || handle === "ne") {
      next.width = Math.max(minSize, next.width);
      next.height = next.width / aspect;
      if (handle === "ne") next.y = bottom - next.height;
    } else {
      next.width = Math.max(minSize, next.width);
      next.height = next.width / aspect;
      next.x = right - next.width;
      if (handle === "nw") next.y = bottom - next.height;
    }
  }

  return clampCropRect(next, imageWidth, imageHeight, aspect, minSize);
}

async function loadOrientedBitmap(file: File): Promise<ImageBitmap> {
  if (typeof createImageBitmap !== "function") {
    throw new Error("This browser cannot crop photos.");
  }
  try {
    return await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    return await createImageBitmap(file);
  }
}

export async function cropImageFile(file: File, crop: CropRect): Promise<File> {
  const bitmap = await loadOrientedBitmap(file);
  try {
    const source = clampCropRect(crop, bitmap.width, bitmap.height, null, 1);
    const longest = Math.max(source.width, source.height);
    const scale = longest > MAX_OUTPUT_SIDE ? MAX_OUTPUT_SIDE / longest : 1;
    const width = Math.max(1, Math.round(source.width * scale));
    const height = Math.max(1, Math.round(source.height * scale));

    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    if (!context) throw new Error("Could not crop photo.");

    context.drawImage(
      bitmap,
      source.x,
      source.y,
      source.width,
      source.height,
      0,
      0,
      width,
      height,
    );

    const blob = await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob(
        (result) => (result ? resolve(result) : reject(new Error("Could not crop photo."))),
        "image/jpeg",
        JPEG_QUALITY,
      );
    });

    const baseName = file.name.replace(/\.[^.]+$/, "").trim() || "photo";
    return new File([blob], `${baseName}.jpg`, {
      type: "image/jpeg",
      lastModified: Date.now(),
    });
  } finally {
    bitmap.close();
  }
}
