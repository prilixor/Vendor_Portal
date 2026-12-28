import { describe, expect, it } from "vitest";
import { canonicalUrlFor, metaForPath } from "./pageMeta";

describe("metaForPath", () => {
  it("gives the public pages their own titles", () => {
    expect(metaForPath("/").title).toBe("BlinksMed — Rent · Manage · Return");
    expect(metaForPath("/about").title).toContain("Rent · Manage · Return");
    expect(metaForPath("/faq").robots).toBe("index,follow");
    expect(metaForPath("/customer/shop").title).toContain("Shop");
  });

  it("keeps private portals out of search", () => {
    expect(metaForPath("/vendor").robots).toBe("noindex,nofollow");
    expect(metaForPath("/admin/orders").robots).toBe("noindex,nofollow");
    expect(metaForPath("/customer/cart").robots).toBe("noindex,nofollow");
    expect(metaForPath("/login").robots).toBe("noindex,nofollow");
  });

  it("indexes the Gujarat city rental pages", () => {
    expect(metaForPath("/rent").title).toBe(
      "Medical Equipment on Rent in Gujarat — BlinksMed — Rent · Manage · Return",
    );
    expect(metaForPath("/rent/ahmedabad").title).toContain("Ahmedabad");
    expect(metaForPath("/rent/ahmedabad").title).toContain("Rent · Manage · Return");
    expect(metaForPath("/rent/rajkot").robots).toBe("index,follow");
    expect(canonicalUrlFor("/rent/vadodara")).toBe("https://blinksmed.com/rent/vadodara");
    expect(metaForPath("/rent/mumbai").robots).toBe("noindex,nofollow");
  });

  it("drops hidden or switched-off city pages from search", () => {
    expect(metaForPath("/rent", { enabled: false, cities: [] }).robots).toBe("noindex,nofollow");
    expect(metaForPath("/rent/ahmedabad", { enabled: true, cities: [] }).robots).toBe("noindex,nofollow");
    expect(canonicalUrlFor("/rent/ahmedabad", { enabled: false, cities: [] })).toBe("https://blinksmed.com/");
  });

  it("points the duplicate contact address at the main contact page", () => {
    expect(canonicalUrlFor("/contact-us")).toBe("https://blinksmed.com/contact");
    expect(canonicalUrlFor("/about/")).toBe("https://blinksmed.com/about");
  });
});
