import { describe, expect, it } from "vitest";
import {
  applyCropDrag,
  clampCropRect,
  cropAspectValue,
  initialCropRect,
} from "./cameraCrop";

describe("cameraCrop", () => {
  it("starts with the full photo for Original", () => {
    expect(initialCropRect(1200, 800, null)).toEqual({
      x: 0,
      y: 0,
      width: 1200,
      height: 800,
    });
  });

  it("centers a square crop inside a wide photo", () => {
    expect(initialCropRect(1200, 800, cropAspectValue("square"))).toEqual({
      x: 200,
      y: 0,
      width: 800,
      height: 800,
    });
  });

  it("keeps a moved crop inside the photo", () => {
    expect(
      applyCropDrag(
        { x: 100, y: 80, width: 200, height: 200 },
        "move",
        500,
        -200,
        400,
        400,
        1,
        40,
      ),
    ).toEqual({ x: 200, y: 0, width: 200, height: 200 });
  });

  it("resizes from the south-east corner and keeps a locked ratio", () => {
    const next = applyCropDrag(
      { x: 40, y: 40, width: 160, height: 160 },
      "se",
      40,
      10,
      400,
      400,
      1,
      40,
    );
    expect(next.width).toBeCloseTo(next.height);
    expect(next.x).toBe(40);
    expect(next.y).toBe(40);
    expect(next.width).toBeGreaterThan(160);
  });

  it("clamps a crop that is larger than the photo", () => {
    expect(clampCropRect({ x: -20, y: -10, width: 900, height: 900 }, 300, 200, null, 24)).toEqual({
      x: 0,
      y: 0,
      width: 300,
      height: 200,
    });
  });
});
