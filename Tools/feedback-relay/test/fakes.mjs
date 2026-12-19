/** In-memory stand-in for a Workers KV namespace. */
export class FakeKv {
  constructor() { this.values = new Map(); }
  async get(key) { return this.values.has(key) ? this.values.get(key) : null; }
  async put(key, value) { this.values.set(key, value); }
  async delete(key) { this.values.delete(key); }
}

/** Records GitHub API calls and answers them; `failIssues` makes issue creation fail. */
export class FakeGitHub {
  constructor() { this.calls = []; this.failIssues = 0; this.nextIssue = 100; this.stored = new Set(); }
  fetch = async (url, init) => {
    const body = init.body === undefined ? undefined : JSON.parse(init.body);
    this.calls.push({ url, method: init.method, body, auth: init.headers.Authorization });
    if (url.includes("/contents/")) {
      const path = url.split("?")[0];
      if (init.method === "GET") return this.stored.has(path) ? Response.json({ sha: "abc" }) : new Response("", { status: 404 });
      // Like GitHub: a PUT without sha to an existing file is refused with 422.
      if (this.stored.has(path)) return Response.json({ message: '"sha" wasn\'t supplied.' }, { status: 422 });
      this.stored.add(path);
      return Response.json({ content: {} }, { status: 201 });
    }
    if (url.endsWith("/issues")) {
      if (this.failIssues > 0) { this.failIssues--; return new Response("boom", { status: 500 }); }
      const number = this.nextIssue++;
      return Response.json({ number, html_url: `https://github.com/aignermax/Lunima/issues/${number}` }, { status: 201 });
    }
    return Response.json({ content: {} }, { status: 201 });
  };
  get issues() { return this.calls.filter((call) => call.url.endsWith("/issues")); }
  get uploads() { return this.calls.filter((call) => call.url.includes("/contents/") && call.method === "PUT"); }
}

export function environment(kv = new FakeKv()) {
  return {
    GITHUB_TOKEN: "test-token", FEEDBACK_KV: kv, ATTACHMENT_REPOSITORY: "aignermax/lunima-feedback-attachments",
    HOURLY_LIMIT_PER_CLIENT: "5", DAILY_LIMIT: "200",
  };
}

export function post(payload, { ip = "203.0.113.7", origin, raw } = {}) {
  const headers = { "Content-Type": "application/json", "CF-Connecting-IP": ip };
  if (origin) headers.Origin = origin;
  return new Request("https://relay.example/report", { method: "POST", headers, body: raw ?? JSON.stringify(payload) });
}
