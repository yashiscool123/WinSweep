// Loads the latest version and download links from the update feed.
// No cookies, no analytics. If the feed fails, the static links stay in place.
(function () {
  "use strict";

  function formatSize(bytes) {
    if (typeof bytes !== "number" || bytes <= 0) return "";
    if (bytes >= 1024 * 1024 * 1024) return (bytes / (1024 * 1024 * 1024)).toFixed(2) + " GB";
    if (bytes >= 1024 * 1024) return (bytes / (1024 * 1024)).toFixed(1) + " MB";
    if (bytes >= 1024) return (bytes / 1024).toFixed(0) + " KB";
    return bytes + " B";
  }

  function formatDate(value) {
    if (!value) return "";
    var date = new Date(value);
    if (isNaN(date.getTime())) return "";
    return date.toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric" });
  }

  function apply(info) {
    if (!info || !info.version) return;

    document.querySelectorAll("[data-version]").forEach(function (node) {
      node.textContent = "v" + info.version;
    });

    var installerLink = document.querySelector('[data-release-link="installer"]');
    if (installerLink && info.installerUrl) installerLink.href = info.installerUrl;

    var portableLink = document.querySelector('[data-release-link="portable"]');
    if (portableLink && info.portableUrl) portableLink.href = info.portableUrl;

    var checksumsLink = document.querySelector('[data-release-link="checksums"]');
    if (checksumsLink && info.checksumsUrl) checksumsLink.href = info.checksumsUrl;

    document.querySelectorAll('[data-release-link="release"]').forEach(function (link) {
      if (info.releasePageUrl) link.href = info.releasePageUrl;
    });

    var installerName = document.querySelector("[data-installer-name]");
    if (installerName) installerName.textContent = "WinSweep-Setup-" + info.version + ".exe";

    var portableName = document.querySelector("[data-portable-name]");
    if (portableName) portableName.textContent = "WinSweep-Portable-" + info.version + ".zip";

    var sha = document.querySelector("[data-installer-sha]");
    if (sha && info.installerSha256) sha.textContent = info.installerSha256;

    var date = document.querySelector("[data-release-date]");
    if (date) {
      var text = formatDate(info.publishedAt);
      if (text) date.textContent = "Released " + text;
    }

    var size = document.querySelector("[data-installer-size]");
    if (size && info.installerSize) size.textContent = formatSize(info.installerSize);
  }

  async function load() {
    var sources = ["/api/update", "/update.json"];
    for (var i = 0; i < sources.length; i++) {
      try {
        var response = await fetch(sources[i], { cache: "no-store", headers: { "Accept": "application/json" } });
        if (!response.ok) continue;
        var info = await response.json();
        if (info && info.version) {
          apply(info);
          return;
        }
      } catch (error) {
        // Try the next source.
      }
    }
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", load);
  } else {
    load();
  }
})();
