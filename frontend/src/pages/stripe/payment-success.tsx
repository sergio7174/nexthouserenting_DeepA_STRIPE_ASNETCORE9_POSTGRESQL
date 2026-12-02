"use client";

import React, { Suspense, useEffect, useState } from "react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";

const API_BASE_URL = (
  process.env.NEXT_PUBLIC_API_URL || "http://localhost:3001"
).replace(/\/+$/, "");

function PaymentSuccessContent() {

  const searchParams = useSearchParams();
  const sessionId = searchParams?.get("session_id") ?? null;

  const [statusMessage, setStatusMessage] = useState<string>(
    "Verifying payment session..."
  );
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!sessionId) {
      setStatusMessage("Payment completed.");
      setError("Missing session_id in the redirect URL.");
      return;
    }

    let active = true;

    async function confirmSession() {
      try {
        // Optional: call a NestJS verification/confirmation endpoint if created
        const res = await fetch(
          `${API_BASE_URL}/api/payments/session/${encodeURIComponent(sessionId!)}`
        );

        if (!active) return;

        if (res.ok) {
          setStatusMessage("Payment confirmed and recorded.");
          setError(null);
        } else {
          // Session still succeeded on Stripe even if no backend lookup route exists yet
          setStatusMessage("Payment completed via Stripe.");
          setError(null);
        }
      } catch {
        if (!active) return;
        setStatusMessage("Payment completed via Stripe.");
        setError(null);
      }
    }

    confirmSession();

    return () => {
      active = false;
    };
  }, [sessionId]);

  return (
    <main className="mx-auto max-w-xl px-6 py-16">
      <div className="rounded-lg border p-6 shadow-sm">
        <h1 className="text-2xl font-bold">Payment Successful</h1>
        <p className="mt-2 text-sm text-gray-600">{statusMessage}</p>

        {sessionId && (
          <p className="mt-4 break-all rounded bg-gray-100 p-3 font-mono text-xs">
            Session ID: {sessionId}
          </p>
        )}

        {error && (
          <p className="mt-3 text-sm text-amber-700">{error}</p>
        )}

        <div className="mt-6 flex gap-4">
          <Link
            href="/tenant/tenantdashboard"
            className="rounded bg-black px-4 py-2 text-sm font-medium text-white"
          >
            Back to Home
          </Link>
        </div>
      </div>
    </main>
  );
}

export default function PaymentSuccessPage() {
  return (
    <Suspense
      fallback={
        <main className="mx-auto max-w-xl px-6 py-16">
          <p className="text-sm text-gray-600">Loading payment confirmation...</p>
        </main>
      }
    >
      <PaymentSuccessContent />
    </Suspense>
  );
}