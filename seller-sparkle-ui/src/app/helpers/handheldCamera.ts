import { useEffect, useState } from "react";

/** True on a phone or tablet browser, where a visible Take photo action is useful. */
export function isHandheldBrowser(): boolean {
  if (typeof window === "undefined") return false;
  return window.matchMedia("(pointer: coarse)").matches || window.matchMedia("(hover: none)").matches;
}

export function useHandheldBrowser(): boolean {
  const [handheld, setHandheld] = useState(false);

  useEffect(() => {
    const update = () => setHandheld(isHandheldBrowser());
    update();
    const coarse = window.matchMedia("(pointer: coarse)");
    const hover = window.matchMedia("(hover: none)");
    coarse.addEventListener("change", update);
    hover.addEventListener("change", update);
    return () => {
      coarse.removeEventListener("change", update);
      hover.removeEventListener("change", update);
    };
  }, []);

  return handheld;
}
