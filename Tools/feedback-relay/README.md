# Lunima feedback relay

A small Cloudflare Worker that turns a report from Lunima's feedback panel (or the agent bridge's
`report_issue` tool) into a GitHub issue in `aignermax/Lunima`. The app never holds GitHub
credentials: the relay keeps the token as a secret.

**Not deployed.** Until a relay URL is configured in a build, Lunima opens a prefilled GitHub
"new issue" page in the browser instead (the user submits it there).

## What it does

- `POST /report` with the JSON contract in [`contract/example-request.json`](contract/example-request.json)
  (mirrors `CAP_Core.Feedback.Relay.FeedbackRelayRequest`).
- Validates everything: schema version, UUID report id, category `bug` / `idea` / `praise`, title ≤ 90
  characters, body ≤ 60,000 characters, at most 3 attachments with safe names, allowed types
  (`image/png` with a real PNG signature, `application/json` for `.lun`/`.json`, `text/plain`),
  ≤ 5 MB each and ≤ 8 MB in total.
- Labels come only from the category: `user-feedback`, plus `bug` for bugs. The request cannot set
  labels, and the relay never adds `agent-task`; maintainers add that by hand after triage.
- `@mentions` in the report are neutralised so a report cannot notify GitHub users.
- Attachments are committed to the `feedback-attachments` branch of a **separate attachments
  repository** (`feedback/<report id>/<file>`) and linked from the issue; screenshots are embedded.
  They are public and cannot be withdrawn once stored. The relay refuses to run without
  `ATTACHMENT_REPOSITORY`, or when it names the code repository.
- Idempotent: a retried `report_id` returns the first issue (`200`, `"duplicate": true`) instead of
  filing it again. Kept for 30 days in Workers KV. A retry after a failed attempt reuses the
  attachment files that attempt already stored.
- **Known limit:** Workers KV is eventually consistent. Two sends of the same `report_id` within a
  few seconds that reach different Cloudflare locations can both miss the record and file two
  issues. Lunima never sends the same report concurrently (one send at a time, retry only after an
  answer), so this needs a client bug or a replayed request; close the duplicate by hand. A
  Durable Object would make it strict if it ever matters.
- Rate limits (approximate, KV is eventually consistent): 5 reports per client per hour and 200 per day
  in total. The client address is only used as a salted SHA-256 key; it is never stored.
- Answers: `201 {issue_url, issue_number, duplicate:false}`; errors `{error, message}` with
  `400 invalid_request`, `404`, `405`, `409 in_progress`, `413 too_large`, `429 rate_limited`
  (with `Retry-After`), `500 misconfigured`, `502 github_error`.
- CORS only for `ALLOWED_ORIGINS` (default the web app at `https://aignermax.github.io`).

## Deploy (maintainer steps)

Prerequisites: a Cloudflare account and `npx wrangler` (Node 20+).

1. **Labels.** Make sure the labels `user-feedback` and `bug` exist in `aignermax/Lunima`
   (`gh label create user-feedback --repo aignermax/Lunima --color 0E8A16`).
2. **Attachments repository.** Create a separate public repository for attachments, e.g.
   `aignermax/lunima-feedback-attachments` (never the code repository: files committed there stay in
   its history for good). Give it a `feedback-attachments` branch and protect it against deletion:
   ```
   gh repo create aignermax/lunima-feedback-attachments --public --add-readme
   git clone https://github.com/aignermax/lunima-feedback-attachments && cd lunima-feedback-attachments
   git switch -c feedback-attachments && git push origin feedback-attachments
   ```
   Set `ATTACHMENT_REPOSITORY` in `wrangler.toml` to it.
3. **Token.** Create a fine-grained personal access token (or a GitHub App installation token) with
   access to exactly these two repositories: *Issues: read and write* on `aignermax/Lunima`, and
   *Contents: read and write* on the attachments repository only. No Contents access to the code
   repository. Short expiry; rotate it.
4. **KV namespace.** `npx wrangler kv namespace create FEEDBACK_KV` and paste the id into
   `wrangler.toml`.
5. **Secret.** `npx wrangler secret put GITHUB_TOKEN` and paste the token.
6. **Deploy.** `npx wrangler deploy`. Note the URL, e.g. `https://lunima-feedback-relay.<account>.workers.dev`.
7. **Point Lunima at it.**
   - Staging test on one machine: set the environment variable
     `LUNIMA_FEEDBACK_RELAY_URL=https://…/report` and start Lunima.
   - Release builds: pass the build property, e.g. `dotnet publish -p:FeedbackRelayUrl=https://…/report`
     (stored as assembly metadata; only `https` URLs are accepted).

### End-to-end staging check

Run this once after deploying, with a throwaway repository first if you prefer
(`GITHUB_REPOSITORY` / `ATTACHMENT_REPOSITORY`):

1. `curl -X POST https://…/report -H "Content-Type: application/json" --data @contract/example-request.json`
   → `201` and an issue link; the issue carries `user-feedback` and `bug`, the screenshot is embedded,
   `design.lun` is linked.
2. Send the same file again → `200` with `"duplicate": true` and the same link; no second issue.
3. Change `category` to `rant` → `400`, nothing filed.
4. Send six different reports quickly → the sixth answers `429`.
5. In Lunima with `LUNIMA_FEEDBACK_RELAY_URL` set: Feedback → write a test report → tick all three
   attachments → *Review what will be sent* → *Send* → the panel shows "issue #N" with *Open the issue*.
6. Close the test issues.

## Configuration

| Variable | Default | Meaning |
|---|---|---|
| `GITHUB_TOKEN` (secret) | — | Token used to create issues and store attachments. Required. |
| `FEEDBACK_KV` (KV binding) | — | Idempotency records and rate-limit counters. Required. |
| `GITHUB_REPOSITORY` | `aignermax/Lunima` | Where issues are filed. |
| `ATTACHMENT_REPOSITORY` | — | Separate repository for attachments. Required; must differ from `GITHUB_REPOSITORY`. |
| `ATTACHMENT_BRANCH` | `feedback-attachments` | Branch for attachments (must exist). |
| `HOURLY_LIMIT_PER_CLIENT` | `5` | Reports per client per hour. |
| `DAILY_LIMIT` | `200` | Reports per day in total. |
| `ALLOWED_ORIGINS` | `https://aignermax.github.io` | Comma-separated origins for the web app (CORS). |

## Tests

`npm test` (or `node --test` in this folder) runs the offline tests: no network, GitHub and KV are
faked. They cover a valid report, labels, mentions, idempotent retry, GitHub failure and retry,
invalid and oversize input, rate limits, missing configuration (including a missing or shared
attachments repository), a retry that reuses stored attachments, and CORS. The C# side checks the
same contract file (`FeedbackRelayContractTests`) and runs these tests when Node is installed
(`FeedbackRelaySourceTests`).

Keep `src/limits.js` in step with `Connect-A-Pic-Core/Feedback/FeedbackLimits.cs`.
