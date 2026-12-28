import { getActiveAccessToken } from "@/app/helpers/authSession";

const SENSITIVE_FOLDERS = [
  "/documents/",
  "/support/",
  "/prescriptions/",
  "/product-documents/",
  "/order-images/",
];

export function isSensitiveUploadUrl(url: string): boolean {
  try {
    const parsed = new URL(url, window.location.origin);
    const path = parsed.pathname.toLowerCase();
    return SENSITIVE_FOLDERS.some((folder) => path.includes(folder));
  } catch {
    const lower = url.toLowerCase();
    return SENSITIVE_FOLDERS.some((folder) => lower.includes(folder));
  }
}

/** Append the signed-in access token so img/iframe requests can open locked upload files. */
export function withUploadAccessToken(url: string): string {
  if (!url || url.startsWith("data:") || url.startsWith("blob:")) return url;
  if (!isSensitiveUploadUrl(url)) return url;
  const token = getActiveAccessToken();
  if (!token) return url;
  try {
    const parsed = new URL(url, window.location.origin);
    parsed.searchParams.set("access_token", token);
    return parsed.toString();
  } catch {
    const join = url.includes("?") ? "&" : "?";
    return `${url}${join}access_token=${encodeURIComponent(token)}`;
  }
}
