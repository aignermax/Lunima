import { RelayError } from "./validate.js";

/**
 * Fixed-window counters in Workers KV: per client per hour and for the whole relay per day.
 * KV is eventually consistent, so the limits are approximate; they stop floods, not single extras.
 */
export async function enforceRateLimit(kv, clientKey, { hourlyPerClient, dailyTotal }, now = Date.now()) {
  const hour = Math.floor(now / 3_600_000);
  const day = Math.floor(now / 86_400_000);
  const clientCounter = `rate:client:${clientKey}:${hour}`;
  const totalCounter = `rate:total:${day}`;
  const clientCount = Number(await kv.get(clientCounter)) || 0;
  const totalCount = Number(await kv.get(totalCounter)) || 0;
  if (clientCount >= hourlyPerClient)
    throw new RelayError(429, "rate_limited", "Too many reports from this client; try again later.", {
      "Retry-After": String(3600 - Math.floor((now % 3_600_000) / 1000)),
    });
  if (totalCount >= dailyTotal)
    throw new RelayError(429, "rate_limited", "The relay's daily limit is reached; try again tomorrow.", {
      "Retry-After": String(86_400 - Math.floor((now % 86_400_000) / 1000)),
    });
  await kv.put(clientCounter, String(clientCount + 1), { expirationTtl: 3600 });
  await kv.put(totalCounter, String(totalCount + 1), { expirationTtl: 86_400 });
}

/** A stable, non-reversible key for the caller's address (the address itself is never stored). */
export async function clientKeyFor(address) {
  const data = new TextEncoder().encode(`lunima-feedback:${address ?? "unknown"}`);
  const digest = await crypto.subtle.digest("SHA-256", data);
  return [...new Uint8Array(digest)].slice(0, 12).map((value) => value.toString(16).padStart(2, "0")).join("");
}
