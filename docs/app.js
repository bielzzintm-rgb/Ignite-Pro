(function () {
  "use strict";

  const RELEASE_API = "https://api.github.com/repos/bielzzintm-rgb/Ignite-Pro/releases/latest";

  // 1. Hero Interactive Tab Switcher
  const tabs = document.querySelectorAll(".showcase-tab");
  const heroImg = document.getElementById("hero-preview-img");
  const heroCaption = document.getElementById("hero-preview-caption");

  tabs.forEach((tab) => {
    tab.addEventListener("click", () => {
      tabs.forEach((t) => t.classList.remove("active"));
      tab.classList.add("active");
      if (heroImg && tab.dataset.src) {
        heroImg.style.opacity = "0.25";
        setTimeout(() => {
          heroImg.src = tab.dataset.src;
          heroImg.style.opacity = "1";
        }, 110);
      }
      if (heroCaption && tab.dataset.caption) {
        heroCaption.textContent = tab.dataset.caption;
      }
    });
  });

  // 2. Full-Resolution Lightbox Modal
  const lightbox = document.getElementById("lightbox");
  const lbImg = document.getElementById("lb-img");
  const lbCaption = document.getElementById("lb-caption");
  const lbClose = document.getElementById("lb-close");

  function openLightbox(src, caption) {
    if (!lightbox || !lbImg) return;
    lbImg.src = src;
    lbImg.alt = caption || "Ignite Pro 7.0";
    if (lbCaption) lbCaption.textContent = caption || "";
    lightbox.classList.add("open");
    lightbox.setAttribute("aria-hidden", "false");
  }

  function closeLightbox() {
    if (!lightbox) return;
    lightbox.classList.remove("open");
    lightbox.setAttribute("aria-hidden", "true");
  }

  document.querySelectorAll(".gallery-card").forEach((card) => {
    card.addEventListener("click", () => {
      openLightbox(card.dataset.full, card.dataset.title);
    });
  });

  const heroZoomBtn = document.getElementById("hero-zoom-btn");
  if (heroZoomBtn && heroImg) {
    heroZoomBtn.addEventListener("click", () => openLightbox(heroImg.src, heroCaption ? heroCaption.textContent : ""));
    heroImg.addEventListener("click", () => openLightbox(heroImg.src, heroCaption ? heroCaption.textContent : ""));
  }

  if (lbClose) lbClose.addEventListener("click", closeLightbox);
  if (lightbox) {
    lightbox.addEventListener("click", (e) => {
      if (e.target === lightbox) closeLightbox();
    });
  }
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape") closeLightbox();
  });

  // 3. Copy SHA-256 button
  const copyBtn = document.getElementById("copy-sha-btn");
  const shaEl = document.getElementById("live-sha");
  if (copyBtn && shaEl) {
    copyBtn.addEventListener("click", async () => {
      try {
        await navigator.clipboard.writeText(shaEl.textContent.trim());
        const prev = copyBtn.textContent;
        copyBtn.textContent = "Copiado!";
        setTimeout(() => { copyBtn.textContent = prev; }, 1800);
      } catch (_) {}
    });
  }

  // 4. Auto-sync latest official single-file .exe Release metadata & SHA-256!
  async function syncLatestRelease() {
    try {
      const resp = await fetch(RELEASE_API, { headers: { Accept: "application/vnd.github+json" } });
      if (!resp.ok) return;
      const data = await resp.json();
      const tag = data.tag_name || "v7.0.3.6";
      const assets = Array.isArray(data.assets) ? data.assets : [];

      const setupAsset = assets.find((a) => a.name && a.name.toLowerCase().endsWith(".exe") && a.name.toLowerCase().includes("setup"));
      const shaAsset = assets.find((a) => a.name && a.name.toUpperCase() === "SHA256.TXT");

      const versionPill = document.getElementById("live-version-pill");
      if (versionPill) versionPill.textContent = `Versão ${tag} • Windows 10 & 11 (x64) • 100% Gratuito`;
      document.querySelectorAll(".js-version-inline").forEach((el) => { el.textContent = tag; });

      if (setupAsset && setupAsset.browser_download_url) {
        document.querySelectorAll(".js-download-link").forEach((a) => {
          a.href = setupAsset.browser_download_url;
        });
        const fnEl = document.getElementById("live-filename");
        if (fnEl) fnEl.textContent = setupAsset.name;
        const szEl = document.getElementById("live-size");
        if (szEl && setupAsset.size) {
          const kb = Math.round(setupAsset.size / 1024);
          szEl.textContent = kb >= 1024 ? `${(kb / 1024).toFixed(2)} MB` : `~${kb} KB`;
        }
      }

      if (shaAsset && shaAsset.browser_download_url && shaEl) {
        // GitHub release asset CORS can block direct fetch on some browsers; keep current verified fallback if blocked
        try {
          const sResp = await fetch(shaAsset.browser_download_url);
          if (sResp.ok) {
            const txt = await sResp.text();
            const m = txt.match(/([a-fA-F0-9]{64})\s+.*Setup.*\.exe/i);
            if (m) shaEl.textContent = m[1].toUpperCase();
          }
        } catch (_) {}
      }
    } catch (_) {
      // Fallback values already pre-populated cleanly for v7.0.3.6!
    }
  }

  syncLatestRelease();
})();
