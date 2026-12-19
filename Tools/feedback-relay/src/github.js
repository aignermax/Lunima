import { BUG_LABEL, FEEDBACK_LABEL } from "./limits.js";
import { RelayError } from "./validate.js";

const API = "https://api.github.com";

/** Labels for a category. Fixed here and never taken from the request; maintainers add triage labels by hand. */
export function labelsFor(category) {
  return category === "bug" ? [FEEDBACK_LABEL, BUG_LABEL] : [FEEDBACK_LABEL];
}

/** Stops "@name" in user text from notifying GitHub users. */
export function neutralizeMentions(text) {
  return text.replace(/@(?=[A-Za-z0-9-])/g, "@\u200b");
}

/** Minimal GitHub REST client for the relay; `fetchImpl` is injectable for tests. */
export class GitHub {
  constructor({ token, repository, attachmentRepository, attachmentBranch, fetchImpl }) {
    this.token = token;
    this.repository = repository;
    this.attachmentRepository = attachmentRepository;
    this.attachmentBranch = attachmentBranch;
    this.fetch = fetchImpl;
  }

  /**
   * Stores one attachment on the attachment branch and returns its links. The path depends only on
   * the report id, so a retried report finds the file its first attempt already stored and reuses it.
   */
  async uploadAttachment(reportId, attachment) {
    const path = `feedback/${reportId}/${attachment.fileName}`;
    const contents = `/repos/${this.attachmentRepository}/contents/${path}`;
    const response = await this.send("PUT", contents, {
      message: `Feedback attachment ${attachment.fileName} for report ${reportId}`,
      content: attachment.content,
      branch: this.attachmentBranch,
    });
    if (response.status === 422 && (await this.send("GET", `${contents}?ref=${encodeURIComponent(this.attachmentBranch)}`)).ok) {
      // Already stored by an earlier attempt of this report: reuse it.
    } else {
      await this.check(response, "PUT", contents);
    }
    const base = `https://github.com/${this.attachmentRepository}`;
    return {
      fileName: attachment.fileName,
      mediaType: attachment.mediaType,
      pageUrl: `${base}/blob/${this.attachmentBranch}/${path}`,
      rawUrl: `${base}/raw/${this.attachmentBranch}/${path}`,
    };
  }

  /** Creates the issue and returns its number and link. */
  async createIssue({ title, body, labels }) {
    const issue = await this.request("POST", `/repos/${this.repository}/issues`, { title, body, labels });
    return { number: issue.number, url: issue.html_url };
  }

  async request(method, path, payload) {
    const response = await this.send(method, path, payload);
    await this.check(response, method, path);
    return response.json();
  }

  async send(method, path, payload) {
    try {
      return await this.fetch(`${API}${path}`, {
        method,
        headers: {
          Authorization: `Bearer ${this.token}`,
          Accept: "application/vnd.github+json",
          "X-GitHub-Api-Version": "2022-11-28",
          "User-Agent": "lunima-feedback-relay",
          "Content-Type": "application/json",
        },
        body: payload === undefined ? undefined : JSON.stringify(payload),
      });
    } catch (error) {
      throw new RelayError(502, "github_unreachable", `GitHub could not be reached: ${error.message}`);
    }
  }

  async check(response, method, path) {
    if (response.ok) return;
    const detail = await response.text().catch(() => "");
    throw new RelayError(502, "github_error", `GitHub answered ${response.status} to ${method} ${path}. ${detail.slice(0, 200)}`);
  }
}

/** The issue body: the report as previewed, plus links to the stored attachments. */
export function composeBody(report, uploaded) {
  let body = neutralizeMentions(report.body);
  if (uploaded.length > 0) {
    body += "\n\n**Attachment files**\n";
    for (const file of uploaded) {
      body += file.mediaType === "image/png"
        ? `\n![${file.fileName}](${file.rawUrl})\n`
        : `- [${file.fileName}](${file.pageUrl})\n`;
    }
  }
  return body;
}
