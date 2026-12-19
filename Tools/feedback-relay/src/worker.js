import {
  MAX_REQUEST_BYTES, DEFAULT_REPOSITORY, DEFAULT_ATTACHMENT_BRANCH, DEFAULT_HOURLY_LIMIT_PER_CLIENT,
  DEFAULT_DAILY_LIMIT, IDEMPOTENCY_TTL_SECONDS,
} from "./limits.js";
import { RelayError, validateReport } from "./validate.js";
import { GitHub, composeBody, labelsFor } from "./github.js";
import { clientKeyFor, enforceRateLimit } from "./rateLimit.js";

const PENDING = "pending";
const PENDING_TTL_SECONDS = 600;

/** Cloudflare Worker entry point. */
export default {
  async fetch(request, env) {
    return handle(request, env, { fetchImpl: fetch, now: Date.now() });
  },
};

/**
 * Handles one request. Lunima POSTs a reviewed report; the relay files it as an issue with the
 * GitHub token it holds as a secret, so the app never ships credentials.
 */
export async function handle(request, env, { fetchImpl, now }) {
  const cors = corsHeaders(request, env);
  if (request.method === "OPTIONS") return new Response(null, { status: 204, headers: cors });
  try {
    const path = new URL(request.url).pathname;
    if (path !== "/" && path !== "/report") throw new RelayError(404, "not_found", "Use POST /report.");
    if (request.method !== "POST") throw new RelayError(405, "method_not_allowed", "Use POST.", { Allow: "POST, OPTIONS" });
    requireConfiguration(env);
    const report = validateReport(await readJson(request));
    const kv = env.FEEDBACK_KV;
    // Workers KV is eventually consistent: two sends of the same report id within a few seconds,
    // from different edge locations, can both miss this record and file two issues (see README).
    const previous = await kv.get(`report:${report.reportId}`);
    if (previous === PENDING) throw new RelayError(409, "in_progress", "This report is being filed; try again in a minute.");
    if (previous) return json({ ...JSON.parse(previous), duplicate: true }, 200, cors);
    const address = request.headers.get("CF-Connecting-IP");
    await enforceRateLimit(kv, await clientKeyFor(address), limits(env), now);
    await kv.put(`report:${report.reportId}`, PENDING, { expirationTtl: PENDING_TTL_SECONDS });
    try {
      const issue = await file(report, env, fetchImpl);
      const stored = { issue_url: issue.url, issue_number: issue.number };
      await kv.put(`report:${report.reportId}`, JSON.stringify(stored), { expirationTtl: IDEMPOTENCY_TTL_SECONDS });
      return json({ ...stored, duplicate: false }, 201, cors);
    } catch (error) {
      await kv.delete(`report:${report.reportId}`);
      throw error;
    }
  } catch (error) {
    if (error instanceof RelayError)
      return json({ error: error.code, message: error.message }, error.status, { ...cors, ...error.headers });
    return json({ error: "internal_error", message: "The relay failed unexpectedly." }, 500, cors);
  }
}

/**
 * Refuses to run half-configured. Attachments must go to their own repository: they become
 * public and cannot be withdrawn, and must never land in the code repository's history.
 */
function requireConfiguration(env) {
  if (!env.GITHUB_TOKEN || !env.FEEDBACK_KV)
    throw new RelayError(500, "misconfigured", "The relay is not configured.");
  const repository = env.GITHUB_REPOSITORY || DEFAULT_REPOSITORY;
  if (!env.ATTACHMENT_REPOSITORY || env.ATTACHMENT_REPOSITORY.toLowerCase() === repository.toLowerCase())
    throw new RelayError(500, "misconfigured", "ATTACHMENT_REPOSITORY must name a separate repository for attachments.");
}

async function file(report, env, fetchImpl) {
  const repository = env.GITHUB_REPOSITORY || DEFAULT_REPOSITORY;
  const github = new GitHub({
    token: env.GITHUB_TOKEN,
    repository,
    attachmentRepository: env.ATTACHMENT_REPOSITORY,
    attachmentBranch: env.ATTACHMENT_BRANCH || DEFAULT_ATTACHMENT_BRANCH,
    fetchImpl,
  });
  const uploaded = [];
  for (const attachment of report.attachments) uploaded.push(await github.uploadAttachment(report.reportId, attachment));
  return github.createIssue({ title: report.title, body: composeBody(report, uploaded), labels: labelsFor(report.category) });
}

async function readJson(request) {
  const declared = Number(request.headers.get("Content-Length"));
  if (declared > MAX_REQUEST_BYTES) throw new RelayError(413, "too_large", "The report is too large.");
  const text = await request.text();
  if (text.length > MAX_REQUEST_BYTES) throw new RelayError(413, "too_large", "The report is too large.");
  try {
    return JSON.parse(text);
  } catch {
    throw new RelayError(400, "invalid_request", "The request is not valid JSON.");
  }
}

function limits(env) {
  return {
    hourlyPerClient: Number(env.HOURLY_LIMIT_PER_CLIENT) || DEFAULT_HOURLY_LIMIT_PER_CLIENT,
    dailyTotal: Number(env.DAILY_LIMIT) || DEFAULT_DAILY_LIMIT,
  };
}

function corsHeaders(request, env) {
  const origin = request.headers.get("Origin");
  const allowed = (env.ALLOWED_ORIGINS || "https://aignermax.github.io").split(",").map((value) => value.trim());
  if (!origin || !allowed.includes(origin)) return {};
  return {
    "Access-Control-Allow-Origin": origin,
    "Access-Control-Allow-Methods": "POST, OPTIONS",
    "Access-Control-Allow-Headers": "Content-Type",
    "Access-Control-Max-Age": "86400",
    Vary: "Origin",
  };
}

function json(value, status, headers) {
  return new Response(JSON.stringify(value), {
    status,
    headers: { "Content-Type": "application/json; charset=utf-8", ...headers },
  });
}
