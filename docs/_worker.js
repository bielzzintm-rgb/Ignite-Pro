const GITHUB_REPO = "bielzzintm-rgb/Ignite-Pro";
const PRIVACY_URL = `https://github.com/${GITHUB_REPO}/blob/main/UX_UI_AUDIT/04_AUDITORIA_LGPD_E_SEGURANCA.md`;

async function fetchLatestReleaseInfo() {
  const apiUrl = `https://api.github.com/repos/${GITHUB_REPO}/releases/latest`;
  const resp = await fetch(apiUrl, {
    headers: {
      "User-Agent": "IgnitePro-Pages/9.0",
      "Accept": "application/vnd.github+json"
    },
    cf: { cacheTtl: 60, cacheEverything: true }
  });
  if (!resp.ok) throw new Error(`GitHub API HTTP ${resp.status}`);
  const rel = await resp.json();
  const assets = Array.isArray(rel.assets) ? rel.assets : [];
  const setup = assets.find((a) => /Setup-x64\.exe$/i.test(a.name)) || assets.find((a) => /\.exe$/i.test(a.name));
  if (!setup) throw new Error("No installer asset found in latest release");
  return {
    tag: rel.tag_name || "v9.0.1.0",
    filename: setup.name,
    size: setup.size || 0,
    downloadUrl: `/download/${encodeURIComponent(setup.name)}`,
    upstreamUrl: setup.browser_download_url
  };
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname;

    if (path === "/privacidade" || path === "/privacidade/") {
      return Response.redirect(PRIVACY_URL, 302);
    }

    if (path === "/api/latest") {
      try {
        const info = await fetchLatestReleaseInfo();
        return new Response(
          JSON.stringify({
            tag: info.tag,
            filename: info.filename,
            size: info.size,
            downloadUrl: info.downloadUrl
          }),
          {
            status: 200,
            headers: {
              "Content-Type": "application/json; charset=utf-8",
              "Cache-Control": "public, max-age=60"
            }
          }
        );
      } catch (err) {
        return new Response(JSON.stringify({ error: String(err) }), {
          status: 502,
          headers: { "Content-Type": "application/json; charset=utf-8" }
        });
      }
    }

    if (path === "/download" || path === "/download/" || path.startsWith("/download/")) {
      try {
        const info = await fetchLatestReleaseInfo();
        const binResp = await fetch(info.upstreamUrl, {
          headers: { "User-Agent": "IgnitePro-Pages/9.0" },
          redirect: "follow"
        });
        if (!binResp.ok) {
          return Response.redirect(info.upstreamUrl, 302);
        }
        const headers = new Headers();
        headers.set("Content-Type", "application/octet-stream");
        headers.set("Content-Disposition", `attachment; filename="${info.filename}"`);
        headers.set("Cache-Control", "public, max-age=120");
        const len = binResp.headers.get("Content-Length");
        if (len) headers.set("Content-Length", len);
        return new Response(binResp.body, { status: 200, headers });
      } catch (err) {
        return Response.redirect(`https://github.com/${GITHUB_REPO}/releases/latest`, 302);
      }
    }

    return env.ASSETS.fetch(request);
  }
};
