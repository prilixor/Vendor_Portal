import { beforeEach, describe, expect, it } from "vitest";
import { isPresignedStorageUrl, withUploadAccessToken } from "./uploadAccess";

const S3_RX =
  "https://rentalmedicalequipments.s3.eu-north-1.amazonaws.com/uploads/vendors/019f8d87-a759-7855-9388-16d20bd98b60/prescriptions/20261229123336251_file.pdf?X-Amz-Expires=7200&X-Amz-Algorithm=AWS4-HMAC-SHA256&X-Amz-Credential=ASIAEXAMPLE%2F20261229%2Feu-north-1%2Fs3%2Faws4_request&X-Amz-Signature=abc123";

describe("withUploadAccessToken", () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    localStorage.setItem("vendor_portal_token", "test-access-token");
  });

  it("leaves signed S3 prescription URLs unchanged", () => {
    expect(isPresignedStorageUrl(S3_RX)).toBe(true);
    expect(withUploadAccessToken(S3_RX)).toBe(S3_RX);
    expect(withUploadAccessToken(S3_RX)).not.toContain("access_token=");
  });

  it("adds the access token to API prescription upload URLs", () => {
    const apiUrl = "https://localhost:5001/uploads/vendors/demo/prescriptions/rx.png";
    const next = withUploadAccessToken(apiUrl);
    expect(next).toContain("access_token=test-access-token");
    expect(next.startsWith(apiUrl)).toBe(true);
  });

  it("adds the access token to relative locked upload paths", () => {
    const next = withUploadAccessToken("/uploads/vendors/demo/prescriptions/rx.png");
    expect(next).toContain("/uploads/vendors/demo/prescriptions/rx.png");
    expect(next).toContain("access_token=test-access-token");
  });

  it("does not add a token to public catalog images", () => {
    const catalog =
      "https://rentalmedicalequipments.s3.eu-north-1.amazonaws.com/uploads/vendors/common/product-images/bed.jpg?X-Amz-Signature=abc123";
    expect(withUploadAccessToken(catalog)).toBe(catalog);
  });
});
