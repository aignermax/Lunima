// Mirrors Connect-A-Pic-Core/Feedback/FeedbackLimits.cs: keep both in step.
export const SCHEMA_VERSION = 1;
export const MAX_TITLE_CHARACTERS = 90;
export const MAX_BODY_CHARACTERS = 60_000;
export const MAX_ATTACHMENTS = 3;
export const MAX_ATTACHMENT_BYTES = 5 * 1024 * 1024;
export const MAX_TOTAL_ATTACHMENT_BYTES = 8 * 1024 * 1024;
// Base64 grows data by 4/3; leave room for the JSON around it.
export const MAX_REQUEST_BYTES = Math.ceil(MAX_TOTAL_ATTACHMENT_BYTES * 4 / 3) + 256 * 1024;
export const FEEDBACK_LABEL = "user-feedback";
export const BUG_LABEL = "bug";
export const CATEGORIES = ["bug", "idea", "praise"];
export const MEDIA_TYPES = {
  "image/png": [".png"],
  "application/json": [".lun", ".json"],
  "text/plain": [".txt", ".md", ".log"],
};
export const DEFAULT_REPOSITORY = "aignermax/Lunima";
export const DEFAULT_ATTACHMENT_BRANCH = "feedback-attachments";
export const DEFAULT_HOURLY_LIMIT_PER_CLIENT = 5;
export const DEFAULT_DAILY_LIMIT = 200;
export const IDEMPOTENCY_TTL_SECONDS = 30 * 24 * 3600;
