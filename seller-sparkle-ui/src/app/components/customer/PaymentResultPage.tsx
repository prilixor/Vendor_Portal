import { useEffect, useMemo } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { CheckCircle2, Lock, Smartphone } from "lucide-react";
import { Button } from "@/app/components/ui/button";

const APP_PACKAGE = "com.blinksmed.customer";

function appUrl(payment: "success" | "failed") {
  return `blinksmed://orders?payment=${payment}`;
}

function androidIntent(payment: "success" | "failed", fallback: string) {
  return `intent://orders?payment=${encodeURIComponent(payment)}#Intent;scheme=blinksmed;package=${APP_PACKAGE};S.browser_fallback_url=${encodeURIComponent(fallback)};end`;
}

/**
 * Public page after AblePay. A phone with the BlinksMed app opens the app.
 * A phone without the app stays here instead of the website login.
 * A computer continues to the orders page.
 */
const PaymentResultPage = () => {
  const [params] = useSearchParams();
  const payment = params.get("payment") === "failed" ? "failed" : "success";
  const stayInBrowser = params.get("web") === "1";
  const paid = payment === "success";

  const openApp = useMemo(() => () => {
    window.location.href = appUrl(payment);
  }, [payment]);

  useEffect(() => {
    const phone = /Android|iPhone|iPad|iPod/i.test(navigator.userAgent);
    if (!phone) {
      window.location.replace(`/customer/orders?payment=${payment}`);
      return;
    }
    if (stayInBrowser || !/Android/i.test(navigator.userAgent)) return;
    const fallback = new URL(window.location.href);
    fallback.searchParams.set("web", "1");
    window.location.replace(androidIntent(payment, fallback.toString()));
  }, [payment, stayInBrowser]);

  return (
    <div className="flex min-h-screen items-center justify-center bg-background px-4">
      <div className="w-full max-w-md rounded-2xl border border-border bg-card px-8 py-10 text-center shadow-sm">
        <div className="mx-auto mb-5 flex h-14 w-14 items-center justify-center rounded-full bg-primary/10 text-primary">
          {paid ? <CheckCircle2 className="h-7 w-7" /> : <Lock className="h-7 w-7" />}
        </div>
        <h1 className="text-xl font-semibold text-foreground">
          {paid ? "Payment successful" : "Payment was not completed"}
        </h1>
        <p className="mt-3 text-sm leading-relaxed text-muted-foreground">
          {paid
            ? "Your order was sent to vendors. If the BlinksMed app is on this phone, open it to see the order."
            : "No money was taken. You can pay again from your orders in the app or on the website."}
        </p>
        {!stayInBrowser && (
          <Button className="mt-6 w-full" onClick={openApp}>
            <Smartphone className="mr-2 h-4 w-4" />
            Open the BlinksMed app
          </Button>
        )}
        <Button variant="outline" className="mt-3 w-full" asChild>
          <Link to={`/customer/orders?payment=${payment}`}>View orders on the website</Link>
        </Button>
      </div>
    </div>
  );
};

export default PaymentResultPage;
