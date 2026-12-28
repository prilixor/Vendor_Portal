import { useEffect } from "react";
import { Link, Navigate, useParams } from "react-router-dom";
import "./landing.css";
import { LandingHeader } from "./LandingHeader";
import { LandingFooter } from "./LandingFooter";
import { usePublicWebsiteContent } from "@/app/hooks/usePublicWebsiteContent";
import { CITY_EQUIPMENT, RENTAL_CITIES, rentalSeoFromContent } from "@/app/seo/rentalCities";

export const CityRentalPage = () => {
  const { citySlug } = useParams();
  const { data } = usePublicWebsiteContent();
  const seo = rentalSeoFromContent(data);
  const cities = seo?.cities ?? RENTAL_CITIES;
  const enabled = seo?.enabled ?? true;
  const slug = (citySlug ?? "").trim().toLowerCase();
  const city = slug ? cities.find((item) => item.slug === slug) : undefined;

  useEffect(() => {
    window.scrollTo(0, 0);
  }, [citySlug]);

  if (seo && !seo.enabled) {
    return <Navigate to="/" replace />;
  }

  if (citySlug && !city) {
    return <Navigate to={enabled ? "/rent" : "/"} replace />;
  }

  const place = city?.name ?? "Gujarat";
  const heading = city
    ? `Medical equipment on rent in ${city.name}`
    : "Medical equipment on rent in Gujarat";

  return (
    <div className="bm-landing-body">
      <div className="bm-bg" aria-hidden="true">
        <span className="bm-orb bm-orb--1"></span>
        <span className="bm-orb bm-orb--2"></span>
      </div>

      <LandingHeader settings={data?.settings} />

      <main>
        <section className="section-block cream">
          <div className="section-inner">
            <div className="page-banner">
              <div className="eyebrow">RENT · MANAGE · RETURN</div>
              <h1>
                {heading.split(" in ")[0]} <span className="accent">in {place}</span>
              </h1>
              <p className="sub">
                {city
                  ? `${city.note} Rent a wheelchair, hospital bed, oxygen machine, and other equipment, with delivery and setup. BlinksMed — Rent · Manage · Return.`
                  : "Choose a city to see wheelchairs, hospital beds, oxygen machines, and other equipment available on rent. BlinksMed — Rent · Manage · Return."}
              </p>
              <div className="btn-row" style={{ marginTop: 20 }}>
                <Link to="/customer/shop" className="btn btn-primary">
                  Browse equipment
                </Link>
                <a href="tel:+918511225390" className="btn btn-secondary">
                  Call +91 8511225390
                </a>
              </div>
            </div>

            <div className="services-head">
              <h2>Equipment on rent in {place}</h2>
            </div>
            <div className="service-grid">
              {CITY_EQUIPMENT.map((item) => (
                <article key={item.name} className="service-card">
                  <h3>{item.name} on rent in {place}</h3>
                  <p>{item.detail}</p>
                  <Link to="/customer/shop" style={{ marginTop: 12, color: "var(--teal-dark)", fontWeight: 650 }}>
                    View on shop
                  </Link>
                </article>
              ))}
            </div>

            <div className="services-head">
              <h2>{city ? "Other cities" : "Cities"}</h2>
              <p>Laboratory chemicals are available to buy from the shop. Rental pages cover equipment only.</p>
            </div>
            <div className="service-grid">
              {cities.filter((item) => item.slug !== city?.slug).map((item) => (
                <Link key={item.slug} to={`/rent/${item.slug}`} className="service-card" style={{ textDecoration: "none" }}>
                  <h3>Medical equipment on rent in {item.name}</h3>
                  <p>{item.note}</p>
                </Link>
              ))}
            </div>
          </div>
        </section>
      </main>

      <LandingFooter />
    </div>
  );
};

export default CityRentalPage;
