import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { randomUUID } from "node:crypto";
import { handle } from "../src/worker.js";
import { MAX_ATTACHMENT_BYTES, MAX_BODY_CHARACTERS } from "../src/limits.js";
import { FakeGitHub, FakeKv, environment, post } from "./fakes.mjs";

const contract = JSON.parse(readFileSync(new URL("../contract/example-request.json", import.meta.url), "utf8"));
const report = (changes = {}) => ({ ...structuredClone(contract), report_id: randomUUID(), ...changes });

async function send(github, env, payload, options) {
  const response = await handle(post(payload, options), env, { fetchImpl: github.fetch, now: Date.UTC(2026, 11, 19, 10) });
  return { status: response.status, body: await response.json().catch(() => null), headers: response.headers };
}

test("the contract example files one issue with bug labels and linked attachments", async () => {
  const github = new FakeGitHub();
  const result = await send(github, environment(), report());
  assert.equal(result.status, 201);
  assert.match(result.body.issue_url, /^https:\/\/github\.com\/aignermax\/Lunima\/issues\/\d+$/);
  assert.equal(github.issues.length, 1);
  assert.deepEqual(github.issues[0].body.labels, ["user-feedback", "bug"]);
  assert.equal(github.issues[0].auth, "Bearer test-token");
  assert.equal(github.uploads.length, 2);
  assert.ok(github.uploads.every((call) => call.url.includes("/repos/aignermax/lunima-feedback-attachments/contents/")),
    "attachments never go to the code repository");
  assert.match(github.issues[0].body.body, /!\[screenshot\.png\]\(https:\/\/github\.com\/aignermax\/lunima-feedback-attachments\/raw\/feedback-attachments\//);
  assert.match(github.issues[0].body.body, /\[design\.lun\]\(/);
});

test("labels come only from the category: never agent-task", async () => {
  const github = new FakeGitHub();
  const result = await send(github, environment(), report({ category: "idea", labels: ["agent-task"], attachments: [] }));
  assert.equal(result.status, 201);
  assert.deepEqual(github.issues[0].body.labels, ["user-feedback"]);
  assert.ok(!JSON.stringify(github.calls).includes("agent-task"));
});

test("mentions in the text cannot notify GitHub users", async () => {
  const github = new FakeGitHub();
  await send(github, environment(), report({ body: "ping @octocat please", attachments: [] }));
  assert.ok(!github.issues[0].body.body.includes("@octocat"));
});

test("a retried report returns the first issue instead of a duplicate", async () => {
  const github = new FakeGitHub();
  const env = environment();
  const payload = report({ attachments: [] });
  const first = await send(github, env, payload);
  const second = await send(github, env, payload);
  assert.equal(first.status, 201);
  assert.equal(second.status, 200);
  assert.equal(second.body.duplicate, true);
  assert.equal(second.body.issue_url, first.body.issue_url);
  assert.equal(github.issues.length, 1);
});

test("a GitHub failure answers 502 and a later retry succeeds once", async () => {
  const github = new FakeGitHub();
  github.failIssues = 1;
  const env = environment();
  const payload = report({ attachments: [] });
  const failed = await send(github, env, payload);
  assert.equal(failed.status, 502);
  assert.equal(failed.body.error, "github_error");
  const retried = await send(github, env, payload);
  assert.equal(retried.status, 201);
  assert.equal(github.issues.filter((call) => call.body.title === payload.title).length, 2);
});

for (const [name, changes] of [
  ["wrong schema", { schema: 2 }],
  ["bad report id", { report_id: "not-a-uuid" }],
  ["unknown category", { category: "rant" }],
  ["empty body", { body: "   " }],
  ["long title", { title: "x".repeat(91) }],
  ["unsafe file name", { attachments: [{ file_name: "../x.png", media_type: "image/png", content_base64: "iVBORw0KGgo=" }] }],
  ["type mismatch", { attachments: [{ file_name: "a.exe", media_type: "image/png", content_base64: "iVBORw0KGgo=" }] }],
  ["fake png", { attachments: [{ file_name: "a.png", media_type: "image/png", content_base64: "AAAAAAAAAAA=" }] }],
  ["bad base64", { attachments: [{ file_name: "a.txt", media_type: "text/plain", content_base64: "!!!" }] }],
]) {
  test(`invalid input is refused without calling GitHub: ${name}`, async () => {
    const github = new FakeGitHub();
    const result = await send(github, environment(), report(changes));
    assert.equal(result.status, 400);
    assert.equal(result.body.error, "invalid_request");
    assert.equal(github.calls.length, 0);
  });
}

test("a retry with attachments reuses the files its first attempt stored", async () => {
  const github = new FakeGitHub();
  github.failIssues = 1;
  const env = environment();
  const payload = report();
  const failed = await send(github, env, payload);
  assert.equal(failed.status, 502);
  assert.equal(github.uploads.length, 2, "the first attempt stored both attachments");

  const retried = await send(github, env, payload);

  assert.equal(retried.status, 201, JSON.stringify(retried.body));
  assert.equal(github.issues.filter((call) => call.body.title === payload.title).length, 2);
  assert.match(github.issues.at(-1).body.body, /screenshot\.png/);
});

for (const [name, changes] of [
  ["no attachment repository", { ATTACHMENT_REPOSITORY: undefined }],
  ["attachments into the code repository", { ATTACHMENT_REPOSITORY: "AignerMax/Lunima" }],
]) {
  test(`the relay refuses to run with ${name}`, async () => {
    const github = new FakeGitHub();
    const result = await send(github, { ...environment(), ...changes }, report());
    assert.equal(result.status, 500);
    assert.equal(result.body.error, "misconfigured");
    assert.equal(github.calls.length, 0);
  });
}

test("oversize body and attachments answer 413", async () => {
  const github = new FakeGitHub();
  const longBody = await send(github, environment(), report({ body: "x".repeat(MAX_BODY_CHARACTERS + 1) }));
  assert.equal(longBody.status, 413);
  const big = Buffer.alloc(MAX_ATTACHMENT_BYTES + 3).toString("base64");
  const bigFile = await send(github, environment(), report({ attachments: [{ file_name: "a.txt", media_type: "text/plain", content_base64: big }] }));
  assert.equal(bigFile.status, 413);
  assert.equal(github.calls.length, 0);
});

test("non-JSON answers 400", async () => {
  const github = new FakeGitHub();
  const result = await send(github, environment(), null, { raw: "{nope" });
  assert.equal(result.status, 400);
});

test("one client is limited per hour; others are not", async () => {
  const github = new FakeGitHub();
  const env = environment();
  for (let index = 0; index < 5; index++)
    assert.equal((await send(github, env, report({ attachments: [] }))).status, 201);
  const limited = await send(github, env, report({ attachments: [] }));
  assert.equal(limited.status, 429);
  assert.equal(limited.body.error, "rate_limited");
  assert.ok(Number(limited.headers.get("Retry-After")) > 0);
  assert.equal((await send(github, env, report({ attachments: [] }), { ip: "198.51.100.1" })).status, 201);
});

test("the relay never stores the caller's address", async () => {
  const kv = new FakeKv();
  await send(new FakeGitHub(), environment(kv), report({ attachments: [] }));
  assert.ok(![...kv.values.keys()].some((key) => key.includes("203.0.113.7")));
});

test("without a token or KV the relay refuses to run", async () => {
  const result = await send(new FakeGitHub(), { FEEDBACK_KV: new FakeKv() }, report());
  assert.equal(result.status, 500);
  assert.equal(result.body.error, "misconfigured");
});

test("only POST /report is served; CORS only for allowed origins", async () => {
  const env = environment();
  const get = await handle(new Request("https://relay.example/report"), env, { fetchImpl: fetch, now: 0 });
  assert.equal(get.status, 405);
  const other = await handle(new Request("https://relay.example/admin", { method: "POST" }), env, { fetchImpl: fetch, now: 0 });
  assert.equal(other.status, 404);
  const preflight = await handle(new Request("https://relay.example/report", {
    method: "OPTIONS", headers: { Origin: "https://aignermax.github.io" } }), env, { fetchImpl: fetch, now: 0 });
  assert.equal(preflight.status, 204);
  assert.equal(preflight.headers.get("Access-Control-Allow-Origin"), "https://aignermax.github.io");
  const foreign = await handle(new Request("https://relay.example/report", {
    method: "OPTIONS", headers: { Origin: "https://evil.example" } }), env, { fetchImpl: fetch, now: 0 });
  assert.equal(foreign.headers.get("Access-Control-Allow-Origin"), null);
});
