// WinSweep rules database publish endpoint for the local WinSweep_RulesDB_Updater app.
// The user approves an upload in the local app. The app sends the full rule set with a
// publish token. This endpoint commits the files and a new manifest to the website repo.
// Vercel environment variables:
//   WINSWEEP_RULES_PUBLISH_TOKEN - shared secret that the local updater sends as a Bearer token
//   GITHUB_RULES_TOKEN          - GitHub token with contents:write on the WinSweep repo
//   GITHUB_TOKEN                - used when GITHUB_RULES_TOKEN is not set

const crypto = require("crypto");

const REPO = "yashiscool123/WinSweep";
const BRANCH = "main";
const ALLOWED = [
  "cleanup-rules.tsv",
  "registry-rules.tsv",
  "browser-rules.tsv",
  "leftover-rules.tsv",
  "installer-aliases.tsv",
  "ai-keywords.txt"
];
const MAX_FILE_BYTES = 2 * 1024 * 1024;
const MAX_TOTAL_BYTES = 8 * 1024 * 1024;
const currentManifest = require("../rules-db/manifest.json");

const BROWSER_FORBIDDEN = [
  "cookies", "login data", "history", "local storage", "session storage", "indexeddb",
  "cachestorage", "bookmarks", "passwords", "web data", "logins.json", "key4.db",
  "cert9.db", "places.sqlite", "formhistory", "logins"
];

function parseVersion(v) {
  if (typeof v !== "string" || !/^\d+(\.\d+){1,3}$/.test(v)) return null;
  const parts = v.split(".").map((n) => parseInt(n, 10));
  while (parts.length < 4) parts.push(0);
  return parts;
}

function compareVersions(a, b) {
  for (let i = 0; i < 4; i++) {
    if (a[i] !== b[i]) return a[i] > b[i] ? 1 : -1;
  }
  return 0;
}

function sha256(text) {
  return crypto.createHash("sha256").update(Buffer.from(text, "utf8")).digest("hex");
}

function dataLines(text) {
  return text.replace(/\r\n/g, "\n").split("\n").filter((l) => l.trim().length > 0 && !l.trimStart().startsWith("#"));
}

function validateRules(files) {
  for (const name of ALLOWED) {
    const text = files[name];
    if (typeof text !== "string" || text.length === 0) return `The rules file '${name}' is empty or missing.`;
    if (text.includes("\u0000")) return `The rules file '${name}' has invalid characters.`;
    if (Buffer.byteLength(text, "utf8") > MAX_FILE_BYTES) return `The rules file '${name}' is too large.`;
  }

  const headerChecks = {
    "cleanup-rules.tsv": ["Id", "Category", "Name", "Type", "Target", "Risk", "DefaultOn"],
    "registry-rules.tsv": ["Id", "Category", "Name", "Type", "Path", "Risk", "DefaultOn"],
    "browser-rules.tsv": ["Id", "Browser", "Category", "Name", "Type", "Target", "Risk", "DefaultOn"],
    "leftover-rules.tsv": ["Id", "Name", "Scope", "Action"],
    "installer-aliases.tsv": ["FileAlias", "InstalledName"]
  };
  for (const [name, cols] of Object.entries(headerChecks)) {
    const lines = dataLines(files[name]);
    if (lines.length === 0) return `The rules file '${name}' has no header.`;
    const header = lines[0].split("\t").map((c) => c.trim());
    for (const col of cols) if (!header.includes(col)) return `The rules file '${name}' is missing the ${col} column.`;
  }

  const linesOf = (name) => dataLines(files[name]).slice(1).map((l) => l.split("\t").map((c) => c.trim()));

  // Catch exceptions thrown by malformed TSV rows.
  try {
    for (const [id, category, , , , risk, defaultOn] of linesOf("cleanup-rules.tsv")) {
      if (category === "Sign-in, License & Keys" && (risk !== "Caution" || defaultOn !== "false"))
        return `Sign-in rule '${id}' must stay Caution and off by default.`;
    }
    for (const row of linesOf("registry-rules.tsv")) {
      const [id, category, , type, , risk, defaultOn] = row;
      if (category === "Sign-in, License & Keys" && (risk !== "Caution" || defaultOn !== "false"))
        return `Sign-in registry rule '${id}' must stay Caution and off by default.`;
      if (type === "OrphanSoftware" && (risk !== "Caution" || defaultOn !== "false"))
        return `Leftover registry rule '${id}' must stay Caution and off by default.`;
    }
    for (const [id, browser, category, , , target, risk, defaultOn] of linesOf("browser-rules.tsv")) {
      if (category !== "Browser Cleaning" || risk !== "Safe" || defaultOn !== "true" || !browser)
        return `Browser rule '${id}' must be a Safe, default-on browser cache rule.`;
      const lower = target.toLowerCase();
      if (BROWSER_FORBIDDEN.some((t) => lower.includes(t)))
        return `Browser rule '${id}' targets cookies, history, sign-in data or site data.`;
    }
    const protectedNames = new Set();
    for (const [id, name, , action] of linesOf("leftover-rules.tsv")) {
      if (!id || !name) return "A leftover rule has no id or name.";
      if (action === "Protect") protectedNames.add(name.toLowerCase());
    }
    for (const [id, name, , action] of linesOf("leftover-rules.tsv")) {
      if (action === "Candidate" && protectedNames.has(name.toLowerCase()))
        return `Leftover candidate '${name}' is also protected.`;
    }
  } catch {
    return "The rules files contain a malformed row.";
  }
  return "";
}

async function github(token, method, path, body) {
  const response = await fetch(`https://api.github.com/repos/${REPO}${path}`, {
    method,
    headers: {
      "Accept": "application/vnd.github+json",
      "Authorization": `Bearer ${token}`,
      "User-Agent": "WinSweep-Rules-Publisher",
      "Content-Type": "application/json"
    },
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: AbortSignal.timeout(15000)
  });
  const text = await response.text();
  let data = null;
  try { data = text ? JSON.parse(text) : null; } catch { data = null; }
  if (!response.ok) {
    const message = data && data.message ? data.message : `GitHub returned ${response.status}`;
    throw new Error(message);
  }
  return data;
}

function tokenMatches(expected, given) {
  const a = Buffer.from(expected, "utf8");
  const b = Buffer.from(given, "utf8");
  return a.length === b.length && crypto.timingSafeEqual(a, b);
}

module.exports = async function handler(req, res) {
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.setHeader("Cache-Control", "no-store");

  if (req.method !== "POST") {
    res.setHeader("Allow", "POST");
    res.status(405).json({ ok: false, error: "Method not allowed" });
    return;
  }

  const publishToken = process.env.WINSWEEP_RULES_PUBLISH_TOKEN || "";
  const githubToken = process.env.GITHUB_RULES_TOKEN || process.env.GITHUB_TOKEN || "";
  if (!publishToken) {
    res.status(503).json({ ok: false, error: "Rules publishing is not configured. Set WINSWEEP_RULES_PUBLISH_TOKEN in the Vercel project." });
    return;
  }
  if (!githubToken) {
    res.status(503).json({ ok: false, error: "Rules publishing is not configured. Set GITHUB_RULES_TOKEN in the Vercel project." });
    return;
  }

  const auth = String(req.headers.authorization || "");
  const given = auth.startsWith("Bearer ") ? auth.slice(7).trim() : "";
  if (!given || !tokenMatches(publishToken, given)) {
    res.status(401).json({ ok: false, error: "The publish token is not correct." });
    return;
  }

  let body = req.body;
  if (typeof body === "string") {
    try { body = JSON.parse(body); } catch { body = null; }
  }
  if (!body || typeof body !== "object") {
    res.status(400).json({ ok: false, error: "Send a JSON body." });
    return;
  }

  const version = String(body.version || "").trim();
  const parsed = parseVersion(version);
  if (!parsed) {
    res.status(400).json({ ok: false, error: "The version must have 1 to 4 number parts, for example 1.0.1." });
    return;
  }
  const current = parseVersion(String(currentManifest.version || "0.0.0")) || [0, 0, 0, 0];
  if (compareVersions(parsed, current) <= 0) {
    res.status(409).json({ ok: false, error: `Version ${version} must be newer than the hosted version ${currentManifest.version}.` });
    return;
  }

  const files = body.files && typeof body.files === "object" ? body.files : null;
  if (!files) {
    res.status(400).json({ ok: false, error: "The upload has no rule files." });
    return;
  }
  const names = Object.keys(files);
  if (names.length !== ALLOWED.length || !ALLOWED.every((n) => names.includes(n))) {
    res.status(400).json({ ok: false, error: "The upload must contain exactly the six WinSweep rules files." });
    return;
  }
  let total = 0;
  for (const name of ALLOWED) total += Buffer.byteLength(String(files[name] || ""), "utf8");
  if (total > MAX_TOTAL_BYTES) {
    res.status(400).json({ ok: false, error: "The rules upload is too large." });
    return;
  }
  const ruleError = validateRules(files);
  if (ruleError) {
    res.status(400).json({ ok: false, error: ruleError });
    return;
  }

  try {
    const manifest = {
      version,
      publishedAt: new Date().toISOString().replace(/\.\d{3}Z$/, "Z"),
      notes: String(body.notes || `Rules database v${version}`).slice(0, 2000),
      files: ALLOWED.map((name) => ({
        name,
        sha256: sha256(files[name]),
        size: Buffer.byteLength(files[name], "utf8"),
        url: `/rules-db/files/${name}`
      }))
    };

    const ref = await github(githubToken, "GET", `/git/ref/heads/${BRANCH}`);
    const parentSha = ref.object.sha;
    const parentCommit = await github(githubToken, "GET", `/git/commits/${parentSha}`);
    const baseTree = parentCommit.tree.sha;

    const tree = [];
    for (const name of ALLOWED) {
      const blob = await github(githubToken, "POST", "/git/blobs", { content: files[name], encoding: "utf-8" });
      tree.push({ path: `website/rules-db/files/${name}`, mode: "100644", type: "blob", sha: blob.sha });
    }
    const manifestText = JSON.stringify(manifest, null, 2) + "\n";
    const manifestBlob = await github(githubToken, "POST", "/git/blobs", { content: manifestText, encoding: "utf-8" });
    tree.push({ path: "website/rules-db/manifest.json", mode: "100644", type: "blob", sha: manifestBlob.sha });

    const newTree = await github(githubToken, "POST", "/git/trees", { base_tree: baseTree, tree });
    const commit = await github(githubToken, "POST", "/git/commits", {
      message: `rules: publish rules database v${version}`,
      tree: newTree.sha,
      parents: [parentSha]
    });
    await github(githubToken, "PATCH", `/git/refs/heads/${BRANCH}`, { sha: commit.sha, force: false });

    res.status(200).json({
      ok: true,
      version,
      commit: commit.sha,
      feedUrl: "https://winsweep.vercel.app/api/rules",
      message: `Rules database v${version} was committed. The website deploy starts now.`
    });
  } catch (error) {
    res.status(502).json({ ok: false, error: `The rules database could not be published: ${error.message}` });
  }
};
