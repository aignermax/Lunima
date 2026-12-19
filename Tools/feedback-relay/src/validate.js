import {
  SCHEMA_VERSION, MAX_TITLE_CHARACTERS, MAX_BODY_CHARACTERS, MAX_ATTACHMENTS, MAX_ATTACHMENT_BYTES,
  MAX_TOTAL_ATTACHMENT_BYTES, CATEGORIES, MEDIA_TYPES,
} from "./limits.js";

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const FILE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/;
const PNG_SIGNATURE = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

/** A request the relay refuses, with the HTTP status and a machine-readable code. */
export class RelayError extends Error {
  constructor(status, code, message, headers = {}) {
    super(message);
    this.status = status;
    this.code = code;
    this.headers = headers;
  }
}

const invalid = (message) => new RelayError(400, "invalid_request", message);
const tooLarge = (message) => new RelayError(413, "too_large", message);

/**
 * Checks a parsed request against the contract and returns a normalised report. Labels are never
 * read from the request: the relay derives them from the category, so a client cannot choose them.
 */
export function validateReport(request) {
  if (typeof request !== "object" || request === null || Array.isArray(request))
    throw invalid("The request must be a JSON object.");
  if (request.schema !== SCHEMA_VERSION) throw invalid(`schema must be ${SCHEMA_VERSION}.`);
  if (typeof request.report_id !== "string" || !UUID.test(request.report_id)) throw invalid("report_id must be a UUID.");
  if (!CATEGORIES.includes(request.category)) throw invalid("category must be bug, idea or praise.");
  const title = requireText(request.title, "title");
  if (title.length > MAX_TITLE_CHARACTERS) throw invalid(`title exceeds ${MAX_TITLE_CHARACTERS} characters.`);
  const body = requireText(request.body, "body");
  if (body.length > MAX_BODY_CHARACTERS) throw tooLarge(`body exceeds ${MAX_BODY_CHARACTERS} characters.`);
  const client = typeof request.client === "string" ? request.client.slice(0, 80) : "unknown";
  return {
    reportId: request.report_id.toLowerCase(),
    category: request.category,
    title,
    body,
    client,
    attachments: validateAttachments(request.attachments ?? []),
  };
}

function requireText(value, name) {
  if (typeof value !== "string" || value.trim().length === 0) throw invalid(`${name} must be a non-empty string.`);
  return value;
}

function validateAttachments(attachments) {
  if (!Array.isArray(attachments)) throw invalid("attachments must be an array.");
  if (attachments.length > MAX_ATTACHMENTS) throw invalid(`At most ${MAX_ATTACHMENTS} attachments.`);
  const names = new Set();
  let total = 0;
  const result = attachments.map((attachment) => {
    const checked = validateAttachment(attachment);
    if (names.has(checked.fileName)) throw invalid(`Duplicate attachment name ${checked.fileName}.`);
    names.add(checked.fileName);
    total += checked.bytes.length;
    return checked;
  });
  if (total > MAX_TOTAL_ATTACHMENT_BYTES) throw tooLarge("The attachments are too large in total.");
  return result;
}

function validateAttachment(attachment) {
  if (typeof attachment !== "object" || attachment === null) throw invalid("Each attachment must be an object.");
  const { file_name: fileName, media_type: mediaType, content_base64: content } = attachment;
  if (typeof fileName !== "string" || !FILE_NAME.test(fileName)) throw invalid("Invalid attachment file name.");
  const extensions = MEDIA_TYPES[mediaType];
  if (!extensions) throw invalid(`Unsupported attachment type ${mediaType}.`);
  if (!extensions.some((extension) => fileName.toLowerCase().endsWith(extension)))
    throw invalid(`${fileName} does not match ${mediaType}.`);
  if (typeof content !== "string" || content.length === 0) throw invalid(`${fileName} has no content.`);
  if (content.length > Math.ceil(MAX_ATTACHMENT_BYTES * 4 / 3) + 4) throw tooLarge(`${fileName} is too large.`);
  const bytes = decodeBase64(content, fileName);
  if (bytes.length > MAX_ATTACHMENT_BYTES) throw tooLarge(`${fileName} is too large.`);
  if (mediaType === "image/png" && !PNG_SIGNATURE.every((value, index) => bytes[index] === value))
    throw invalid(`${fileName} is not a PNG image.`);
  return { fileName, mediaType, content, bytes };
}

function decodeBase64(content, fileName) {
  if (!/^[A-Za-z0-9+/]*={0,2}$/.test(content) || content.length % 4 !== 0) throw invalid(`${fileName} is not valid base64.`);
  const binary = atob(content);
  const bytes = new Uint8Array(binary.length);
  for (let index = 0; index < binary.length; index++) bytes[index] = binary.charCodeAt(index);
  return bytes;
}
