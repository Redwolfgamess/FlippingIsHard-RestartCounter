"use strict";

// The revision belongs to the HTML that is currently loaded in the browser source.
function refreshUrl(currentUrl, revision) {
  const url = new URL(currentUrl);
  // Avoid a reload loop if a browser still serves a stale document for this revision.
  if (url.searchParams.get("_overlay") === revision) return null;
  url.searchParams.set("_overlay", revision);
  return url.href;
}

function watchOverlay(revision) {
  async function check() {
    try {
      const response = await fetch("/overlay-revision", { cache: "no-store" });
      if (response.ok) {
        const latest = (await response.text()).trim();
        if (latest && latest !== revision) {
          const target = refreshUrl(window.location.href, latest);
          if (target) { window.location.replace(target); return; }
        }
      }
    } catch (_) { /* The game may be closed while OBS remains open. */ }
    // Schedule after the request finishes so checks cannot overlap.
    setTimeout(check, 2000);
  }
  check();
}

if (typeof document !== "undefined") {
  const revision = document.currentScript && document.currentScript.dataset.revision;
  if (revision) watchOverlay(revision);
}
if (typeof module !== "undefined") module.exports = { refreshUrl };
