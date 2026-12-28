import { RENTAL_CITIES, type RentalSeoState } from "./rentalCities";

export type PageMeta = {
  title: string;
  description: string;
  robots: "index,follow" | "noindex,nofollow";
  /** When set, the canonical URL uses this path instead of the open address. */
  canonicalPath?: string;
};

const DESCRIPTION =
  "BlinksMed medical equipment rental marketplace. Browse, rent, manage, and return equipment in one place.";

const PRIVATE: PageMeta = {
  title: "BlinksMed",
  description: DESCRIPTION,
  robots: "noindex,nofollow",
};

const EXACT: Record<string, PageMeta> = {
  "/": {
    title: "BlinksMed — Rent · Manage · Return",
    description: DESCRIPTION,
    robots: "index,follow",
  },
  "/about": {
    title: "About BlinksMed — Rent · Manage · Return",
    description: "Learn how BlinksMed helps customers rent and manage medical equipment in one place.",
    robots: "index,follow",
  },
  "/faq": {
    title: "FAQ — BlinksMed — Rent · Manage · Return",
    description: "Answers about renting medical equipment on BlinksMed, including orders, delivery, and returns.",
    robots: "index,follow",
  },
  "/contact": {
    title: "Contact BlinksMed — Rent · Manage · Return",
    description: "Contact BlinksMed about medical equipment rental, orders, and support.",
    robots: "index,follow",
  },
  "/contact-us": {
    title: "Contact BlinksMed — Rent · Manage · Return",
    description: "Contact BlinksMed about medical equipment rental, orders, and support.",
    robots: "index,follow",
    canonicalPath: "/contact",
  },
  "/customer/shop": {
    title: "Shop — BlinksMed — Rent · Manage · Return",
    description: "Browse medical equipment available to rent or buy on BlinksMed.",
    robots: "index,follow",
  },
  "/terms-and-conditions": {
    title: "Terms and Conditions — BlinksMed — Rent · Manage · Return",
    description: "Terms and conditions for using the BlinksMed medical equipment marketplace.",
    robots: "index,follow",
  },
  "/privacy-policy": {
    title: "Privacy Policy — BlinksMed — Rent · Manage · Return",
    description: "How BlinksMed collects, uses, and protects personal information.",
    robots: "index,follow",
  },
  "/vendor-seller-policy": {
    title: "Vendor Seller Policy — BlinksMed — Rent · Manage · Return",
    description: "Rules for vendors who list and rent medical equipment on BlinksMed.",
    robots: "index,follow",
  },
  "/rental-and-purchase-policy": {
    title: "Rental and Purchase Policy — BlinksMed — Rent · Manage · Return",
    description: "How renting and buying medical equipment works on BlinksMed.",
    robots: "index,follow",
  },
  "/cancellation-refund-policy": {
    title: "Cancellation and Refund Policy — BlinksMed — Rent · Manage · Return",
    description: "Cancellation and refund rules for BlinksMed equipment orders.",
    robots: "index,follow",
  },
  "/shipping-delivery-policy": {
    title: "Shipping and Delivery Policy — BlinksMed — Rent · Manage · Return",
    description: "How BlinksMed delivers rented and purchased medical equipment.",
    robots: "index,follow",
  },
  "/grievance-redressal-policy": {
    title: "Grievance Redressal Policy — BlinksMed — Rent · Manage · Return",
    description: "How to raise and escalate a grievance with BlinksMed.",
    robots: "index,follow",
  },
};

const PRIVATE_PREFIXES = [
  "/admin",
  "/vendor",
  "/login",
  "/register",
  "/forgot-password",
  "/reset-password",
  "/verify-email",
  "/verify-email-sent",
  "/customer/login",
  "/customer/register",
  "/customer/cart",
  "/customer/checkout",
  "/customer/orders",
  "/customer/dashboard",
  "/customer/addresses",
  "/customer/settings",
  "/customer/notifications",
  "/customer/support",
  "/customer/expirations",
  "/customer/profile",
  "/impersonation",
  "/payment",
  "/delete-account",
];

export function normalizePath(pathname: string): string {
  let path = pathname || "/";
  if (path.length > 1 && path.endsWith("/")) path = path.slice(0, -1);
  return path || "/";
}

function rentalState(state?: RentalSeoState): RentalSeoState {
  return state ?? { enabled: true, cities: RENTAL_CITIES };
}

export function metaForPath(pathname: string, rental?: RentalSeoState): PageMeta {
  const path = normalizePath(pathname);
  const exact = EXACT[path];
  if (exact) return exact;
  const cities = rentalState(rental);
  if (path === "/rent" || path.startsWith("/rent/")) {
    if (!cities.enabled) {
      return { ...PRIVATE, title: "Page not found — BlinksMed", canonicalPath: "/" };
    }
  }
  if (path === "/rent") {
    const names = cities.cities.map((city) => city.name);
    const preview = names.slice(0, 5).join(", ");
    const more = names.length > 5 ? ", and other Gujarat cities" : "";
    return {
      title: "Medical Equipment on Rent in Gujarat — BlinksMed — Rent · Manage · Return",
      description: preview
        ? `Rent wheelchairs, hospital beds, oxygen machines, and other medical equipment in ${preview}${more}.`
        : "Rent wheelchairs, hospital beds, oxygen machines, and other medical equipment in Gujarat.",
      robots: "index,follow",
    };
  }
  if (path.startsWith("/rent/")) {
    const slug = path.slice("/rent/".length);
    const city = slug.includes("/") ? undefined : cities.cities.find((item) => item.slug === slug);
    if (!city) {
      return { ...PRIVATE, title: "Page not found — BlinksMed", canonicalPath: "/rent" };
    }
    return {
      title: `Medical Equipment on Rent in ${city.name} — BlinksMed — Rent · Manage · Return`,
      description: `Rent a wheelchair, hospital bed, oxygen machine, and other medical equipment in ${city.name}. Delivery and setup from BlinksMed.`,
      robots: "index,follow",
    };
  }
  if (path.startsWith("/customer/shop/")) {
    return {
      title: "Shop — BlinksMed — Rent · Manage · Return",
      description: "Rent or buy this medical equipment on BlinksMed.",
      robots: "index,follow",
    };
  }
  if (path.startsWith("/dr/")) {
    return {
      title: "Doctor — BlinksMed — Rent · Manage · Return",
      description: "Doctor profile on BlinksMed.",
      robots: "index,follow",
    };
  }
  if (PRIVATE_PREFIXES.some((prefix) => path === prefix || path.startsWith(`${prefix}/`))) {
    return PRIVATE;
  }
  return { ...PRIVATE, title: "Page not found — BlinksMed" };
}

export function canonicalUrlFor(pathname: string, rental?: RentalSeoState): string {
  const meta = metaForPath(pathname, rental);
  const path = meta.canonicalPath ?? normalizePath(pathname);
  return `https://blinksmed.com${path === "/" ? "/" : path}`;
}

function setMeta(attr: "name" | "property", key: string, content: string) {
  let el = document.head.querySelector(`meta[${attr}="${key}"]`);
  if (!el) {
    el = document.createElement("meta");
    el.setAttribute(attr, key);
    document.head.appendChild(el);
  }
  el.setAttribute("content", content);
}

export function applyPageMeta(meta: PageMeta) {
  document.title = meta.title;
  setMeta("name", "description", meta.description);
  setMeta("property", "og:title", meta.title);
  setMeta("property", "og:description", meta.description);
  setMeta("name", "twitter:title", meta.title);
  setMeta("name", "twitter:description", meta.description);
  setMeta("name", "robots", meta.robots);
}

export function applyListingMeta(title: string) {
  const name = title.trim();
  if (!name) return;
  applyPageMeta({
    title: `${name} — BlinksMed — Rent · Manage · Return`,
    description: `Rent or buy ${name} on BlinksMed.`,
    robots: "index,follow",
  });
}
