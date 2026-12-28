export type RentalCity = {
  slug: string;
  name: string;
  note: string;
};

/** Gujarat rental cities, nearest to Ahmedabad first. */
export const RENTAL_CITIES: RentalCity[] = [
  {
    slug: "ahmedabad",
    name: "Ahmedabad",
    note: "Home care and hospital discharge across Ahmedabad, including Ambli and Bopal.",
  },
  {
    slug: "gandhinagar",
    name: "Gandhinagar",
    note: "Equipment for home recovery and clinics in Gandhinagar.",
  },
  {
    slug: "vadodara",
    name: "Vadodara",
    note: "Rental equipment for patients and hospitals in Vadodara.",
  },
  {
    slug: "bhavnagar",
    name: "Bhavnagar",
    note: "Home-care equipment for families in Bhavnagar.",
  },
  {
    slug: "rajkot",
    name: "Rajkot",
    note: "Medical equipment rental for families and clinics in Rajkot.",
  },
  {
    slug: "surat",
    name: "Surat",
    note: "Medical equipment rental for homes and clinics in Surat.",
  },
  {
    slug: "jamnagar",
    name: "Jamnagar",
    note: "Rental equipment for recovery at home in Jamnagar.",
  },
  {
    slug: "junagadh",
    name: "Junagadh",
    note: "Hospital beds, wheelchairs, and oxygen machines for Junagadh.",
  },
];

export type CityEquipment = {
  name: string;
  detail: string;
};

/** Equipment groups that are actually listed on the public shop. */
export const CITY_EQUIPMENT: CityEquipment[] = [
  { name: "Wheelchair", detail: "Wheelchairs for home recovery and hospital discharge." },
  { name: "Walker", detail: "Classic and imported walkers for daily mobility." },
  { name: "Backrest", detail: "Backrests for patients who need support in bed." },
  { name: "Hospital bed", detail: "Motorized and semi-fowler beds for care at home." },
  { name: "Airbed", detail: "Air mattresses for patients who need pressure relief." },
  { name: "Oxygen machine", detail: "Oxygen concentrators for respiratory care." },
  { name: "BiPAP", detail: "BiPAP machines for patients who need breathing support." },
  { name: "Suction machine", detail: "Single and double bottle suction machines." },
  { name: "Patient monitor", detail: "Monitors for home and clinical observation." },
];

export function cityBySlug(slug: string | undefined): RentalCity | undefined {
  const key = (slug ?? "").trim().toLowerCase();
  if (!key) return undefined;
  return RENTAL_CITIES.find((city) => city.slug === key);
}

export type RentalSeoState = {
  enabled: boolean;
  cities: RentalCity[];
};

/** Published cities from website content. Missing data keeps the built-in list. */
export function rentalSeoFromContent(content?: {
  settings?: { showRentalCities?: boolean };
  rentalCities?: { slug: string; name: string; note?: string; isPublished?: boolean }[] | null;
} | null): RentalSeoState | undefined {
  if (!content || content.rentalCities == null) return undefined;
  const cities = content.rentalCities
    .filter((city) => city.isPublished !== false && city.slug && city.name)
    .map((city) => ({
      slug: city.slug.trim().toLowerCase(),
      name: city.name.trim(),
      note: (city.note ?? "").trim(),
    }));
  return {
    enabled: content.settings?.showRentalCities !== false,
    cities,
  };
}
