// WinSweep update feed for the desktop app and the website.
// Reads the latest published GitHub release and returns a small JSON manifest.
// No cookies, no analytics, no personal data.

const REPO = "yashiscool123/WinSweep";
const WEBSITE = "https://winsweep.vercel.app";

// Fallback if GitHub is not reachable. Keep in sync with website/update.json.
const FALLBACK = {
  version: "1.5.0",
  publishedAt: "2026-12-24T00:00:00Z",
  notes: "WinSweep AI Cleaner v1.5.0 adds separate rules database updates from winsweep.vercel.app with an automatic restart after a rules update, and saves the disk and scan result check boxes you change.",
  releasePageUrl: `https://github.com/${REPO}/releases/latest`,
  installerUrl: `https://github.com/${REPO}/releases/latest/download/WinSweep-Setup-1.5.0.exe`,
  portableUrl: `https://github.com/${REPO}/releases/latest/download/WinSweep-Portable-1.5.0.zip`,
  checksumsUrl: `https://github.com/${REPO}/releases/latest/download/SHA256SUMS.txt`,
  installerSha256: "7fe633fafd5ab495e67d802d167aa362e4cba90d38501b0ff079789d7c4ed2a3",
  installerSize: 36979496,
  portableSha256: "0027a5fbe32be8b68294512338688ade9fe402a5701d15e849222ed80e784e82",
  portableSize: 46727806,
  websiteUrl: WEBSITE
};

function assetSha256(asset) {
  if (!asset || typeof asset.digest !== "string") return null;
  return asset.digest.startsWith("sha256:") ? asset.digest.slice(7).toLowerCase() : null;
}

module.exports = async function handler(req, res) {
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.setHeader("Cache-Control", "public, s-maxage=300, stale-while-revalidate=3600");

  if (req.method !== "GET" && req.method !== "HEAD") {
    res.setHeader("Allow", "GET, HEAD");
    res.status(405).json({ error: "Method not allowed" });
    return;
  }

  try {
    const headers = {
      "Accept": "application/vnd.github+json",
      "User-Agent": "WinSweep-Update-Feed"
    };
    if (process.env.GITHUB_TOKEN) {
      headers["Authorization"] = `Bearer ${process.env.GITHUB_TOKEN}`;
    }

    const response = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, {
      headers,
      signal: AbortSignal.timeout(8000)
    });
    if (!response.ok) throw new Error(`GitHub API returned ${response.status}`);

    const release = await response.json();
    if (!release || release.draft || release.prerelease) throw new Error("No stable release found");

    const version = String(release.tag_name || "").replace(/^v/i, "").trim();
    if (!/^\d+(\.\d+){1,3}$/.test(version)) throw new Error("Release tag is not a version");

    const assets = Array.isArray(release.assets) ? release.assets : [];
    const installer = assets.find((a) => /^WinSweep-Setup-.*\.exe$/i.test(a.name));
    const portable = assets.find((a) => /^WinSweep-Portable-.*\.zip$/i.test(a.name));
    const checksums = assets.find((a) => a.name === "SHA256SUMS.txt");

    const payload = {
      version,
      publishedAt: release.published_at || null,
      notes: release.body || "",
      releasePageUrl: release.html_url || `https://github.com/${REPO}/releases/latest`,
      installerUrl: installer?.browser_download_url || null,
      portableUrl: portable?.browser_download_url || null,
      checksumsUrl: checksums?.browser_download_url || null,
      installerSha256: assetSha256(installer),
      installerSize: installer?.size || null,
      portableSha256: assetSha256(portable),
      portableSize: portable?.size || null,
      websiteUrl: WEBSITE
    };

    if (!payload.installerUrl || !payload.portableUrl) {
      // Still return a usable feed when an asset name is unexpected.
      payload.installerUrl = payload.installerUrl || FALLBACK.installerUrl;
      payload.portableUrl = payload.portableUrl || FALLBACK.portableUrl;
    }

    res.status(200).json(payload);
  } catch (error) {
    res.setHeader("X-Update-Feed-Fallback", "1");
    res.status(200).json(FALLBACK);
  }
};
