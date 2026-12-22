import { ReactNode, useRef } from "react";
import { Avatar, AvatarFallback, AvatarImage } from "@/app/components/ui/avatar";
import { cn } from "@/app/helpers/utils";

/** S3 signed URLs change on every poll; the file path stays the same. */
function photoIdentity(url?: string | null) {
  const value = url?.trim() ?? "";
  if (!value) return "";
  const query = value.indexOf("?");
  return query >= 0 ? value.slice(0, query) : value;
}

type AdminProfileAvatarProps = {
  photoUrl?: string | null;
  initials?: string | null;
  fallback?: ReactNode;
  className?: string;
  fallbackClassName?: string;
};

export function personInitials(name?: string | null, fallback = "?") {
  const source = (name || fallback).trim();
  const parts = source.split(/\s+/).filter(Boolean);
  if (parts.length >= 2) return `${parts[0][0]}${parts[1][0]}`.toUpperCase();
  return source.slice(0, 2).toUpperCase() || "?";
}

export function vendorInitials(businessName?: string | null, email?: string) {
  const source = (businessName || email || "?").trim();
  const parts = source.split(/[\s._@-]+/).filter(Boolean);
  if (parts.length >= 2) return `${parts[0][0]}${parts[1][0]}`.toUpperCase();
  return source.slice(0, 2).toUpperCase();
}

export function AdminProfileAvatar({
  photoUrl,
  initials,
  fallback,
  className,
  fallbackClassName,
}: AdminProfileAvatarProps) {
  const identity = photoIdentity(photoUrl);
  const cached = useRef({ identity: "", src: "" });
  if (identity !== cached.current.identity) {
    cached.current = { identity, src: photoUrl?.trim() ?? "" };
  }
  const src = cached.current.src;
  const hasPhoto = !!src;
  return (
    <Avatar key={identity || "no-photo"} className={cn("h-11 w-11", className)}>
      {hasPhoto ? <AvatarImage src={src} alt="" className="object-cover" /> : null}
      <AvatarFallback delayMs={0} className={cn("text-sm font-semibold", fallbackClassName)}>
        {initials || fallback}
      </AvatarFallback>
    </Avatar>
  );
}
