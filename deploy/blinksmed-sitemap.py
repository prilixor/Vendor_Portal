#!/usr/bin/env python3
"""Rebuild https://blinksmed.com/sitemap.xml from the public catalog and rental cities.

Approved shop listings and published rental cities are included automatically.
A failed catalog or website-content call keeps the previous sitemap file.
"""

import json
import os
import re
import sys
import urllib.request
import xml.sax.saxutils
from pathlib import Path

OUT = Path("/var/www/sitemap/sitemap.xml")
LISTINGS_API = "https://api.blinksmed.com/api/customers/catalog/listings/summaries"
CONTENT_API = "https://api.blinksmed.com/api/common/website-content"
PAGE_SIZE = 50
ORIGIN = "https://blinksmed.com"

CORE_PAGES = [
    (f"{ORIGIN}/", "weekly", "1.0"),
    (f"{ORIGIN}/about", "monthly", "0.8"),
    (f"{ORIGIN}/faq", "monthly", "0.8"),
    (f"{ORIGIN}/contact", "monthly", "0.8"),
    (f"{ORIGIN}/customer/shop", "daily", "0.9"),
]

LEGAL_PAGES = [
    (f"{ORIGIN}/terms-and-conditions", "yearly", "0.3"),
    (f"{ORIGIN}/privacy-policy", "yearly", "0.3"),
    (f"{ORIGIN}/vendor-seller-policy", "yearly", "0.3"),
    (f"{ORIGIN}/rental-and-purchase-policy", "yearly", "0.3"),
    (f"{ORIGIN}/cancellation-refund-policy", "yearly", "0.3"),
    (f"{ORIGIN}/shipping-delivery-policy", "yearly", "0.3"),
    (f"{ORIGIN}/grievance-redressal-policy", "yearly", "0.3"),
]


def fetch_json(url):
    with urllib.request.urlopen(url, timeout=30) as response:
        return json.load(response)


def fetch_listings():
    page = 1
    items = []
    total = None
    while True:
        url = f"{LISTINGS_API}?page={page}&pageSize={PAGE_SIZE}"
        payload = fetch_json(url)
        batch = payload.get("items") or []
        items.extend(batch)
        total = int(payload.get("totalCount") or 0)
        if not batch or page * PAGE_SIZE >= total:
            break
        page += 1
    return items


def normalize_slug(value):
    parts = re.findall(r"[a-z0-9]+", (value or "").strip().lower())
    slug = "-".join(parts)
    return slug[:80].strip("-")


def fetch_city_slugs():
    """Published cities from admin website content, in the saved order.

    The public content endpoint already drops unpublished cities and returns
    an empty list when the Cities section is switched off.
    """
    payload = fetch_json(CONTENT_API)
    settings = payload.get("settings") or {}
    if settings.get("showRentalCities") is False:
        return []
    cities = payload.get("rentalCities")
    if not isinstance(cities, list):
        raise RuntimeError("rental cities missing from website content")

    slugs = []
    seen = set()
    for city in cities:
        if not isinstance(city, dict) or city.get("isPublished") is False:
            continue
        slug = normalize_slug(city.get("slug") or city.get("name") or "")
        if not slug or slug in seen:
            continue
        seen.add(slug)
        slugs.append(slug)
    return slugs


def url_node(loc, changefreq, priority):
    safe = xml.sax.saxutils.escape(loc)
    return (
        "  <url>\n"
        f"    <loc>{safe}</loc>\n"
        f"    <changefreq>{changefreq}</changefreq>\n"
        f"    <priority>{priority}</priority>\n"
        "  </url>"
    )


def build_xml(listings, city_slugs):
    nodes = [url_node(loc, freq, priority) for loc, freq, priority in CORE_PAGES]
    if city_slugs:
        nodes.append(url_node(f"{ORIGIN}/rent", "weekly", "0.8"))
        for slug in city_slugs:
            nodes.append(url_node(f"{ORIGIN}/rent/{slug}", "weekly", "0.8"))
    nodes.extend(url_node(loc, freq, priority) for loc, freq, priority in LEGAL_PAGES)

    seen = set()
    for item in listings:
        listing_id = str(item.get("id") or "").strip()
        if not listing_id or listing_id in seen:
            continue
        seen.add(listing_id)
        nodes.append(
            url_node(
                f"{ORIGIN}/customer/shop/{listing_id}",
                "daily",
                "0.7",
            )
        )
    body = "\n".join(nodes)
    return (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n'
        f"{body}\n"
        "</urlset>\n"
    )


def main():
    listings = fetch_listings()
    city_slugs = fetch_city_slugs()
    xml = build_xml(listings, city_slugs)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    tmp = OUT.with_suffix(".xml.tmp")
    tmp.write_text(xml, encoding="utf-8")
    os.chmod(tmp, 0o644)
    os.replace(tmp, OUT)
    print(
        f"sitemap urls={xml.count('<loc>')} products={len(listings)} cities={len(city_slugs)}"
    )


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"sitemap refresh failed: {exc}", file=sys.stderr)
        sys.exit(1)
