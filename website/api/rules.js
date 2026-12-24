// WinSweep rules database feed for the desktop app.
// Returns the manifest of the hosted rules database. Checked separately from app updates.
// No cookies, no analytics, no personal data.

const manifest = require("../rules-db/manifest.json");

const ALLOWED = new Set([
  "cleanup-rules.tsv",
  "registry-rules.tsv",
  "browser-rules.tsv",
  "leftover-rules.tsv",
  "installer-aliases.tsv",
  "ai-keywords.txt"
]);

function validManifest(m) {
  if (!m || typeof m.version !== "string" || !/^\d+(\.\d+){1,3}$/.test(m.version)) return false;
  if (!Array.isArray(m.files)) return false;
  const seen = new Set();
  for (const f of m.files) {
    if (!f || !ALLOWED.has(f.name) || seen.has(f.name)) return false;
    if (typeof f.sha256 !== "string" || !/^[0-9a-f]{64}$/i.test(f.sha256)) return false;
    seen.add(f.name);
  }
  return seen.size === ALLOWED.size;
}

module.exports = async function handler(req, res) {
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.setHeader("Cache-Control", "public, s-maxage=300, stale-while-revalidate=3600");

  if (req.method !== "GET" && req.method !== "HEAD") {
    res.setHeader("Allow", "GET, HEAD");
    res.status(405).json({ error: "Method not allowed" });
    return;
  }

  if (!validManifest(manifest)) {
    res.status(503).json({ error: "The rules database manifest is not valid." });
    return;
  }

  if (req.method === "HEAD") {
    res.status(200).end();
    return;
  }
  res.status(200).json(manifest);
};
