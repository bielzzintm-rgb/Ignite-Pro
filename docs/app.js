(function () {
  "use strict";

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
    lbImg.alt = caption || "Ignite Pro";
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

  // 3. Auto-sync live with latest official GitHub Release via Cloudflare Worker (/api/latest)
  async function syncLatestRelease() {
    try {
      const resp = await fetch("/api/latest", { cache: "no-store" });
      if (!resp.ok) return;
      const data = await resp.json();
      const tag = data.tag || "";

      const versionPill = document.getElementById("live-version-pill");
      if (versionPill && tag) {
        versionPill.textContent = `Versão ${tag} • Windows 10 & 11 (x64) • 100% Gratuito`;
      }
      if (tag) {
        document.querySelectorAll(".js-version-inline").forEach((el) => { el.textContent = tag; });
      }
      if (data.downloadUrl) {
        document.querySelectorAll(".js-download-link").forEach((a) => {
          a.href = data.downloadUrl;
        });
      }
      if (data.filename) {
        const fnEl = document.getElementById("live-filename");
        if (fnEl) fnEl.textContent = data.filename;
      }
      if (data.size) {
        const szEl = document.getElementById("live-size");
        if (szEl) {
          const kb = Math.round(data.size / 1024);
          szEl.textContent = kb >= 1024 ? `${(kb / 1024).toFixed(2)} MB` : `~${kb} KB`;
        }
      }
    } catch (_) {}
  }

  syncLatestRelease();
})();
