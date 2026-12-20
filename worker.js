export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const p = url.pathname;

    // Fetch raw pre-compressed bytes with identity encoding so edge never double-compresses.
    const assetReq = new Request(request.url, {
      method: request.method,
      headers: { "Accept-Encoding": "identity" },
    });
    const res = await env.ASSETS.fetch(assetReq);
    if (!res.ok) return res;

    const headers = new Headers(res.headers);
    if (p.endsWith(".wasm.br")) {
      headers.set("Content-Type", "application/wasm");
    } else if (p.endsWith(".js.br")) {
      headers.set("Content-Type", "application/javascript; charset=utf-8");
    } else if (p.endsWith(".data.br")) {
      headers.set("Content-Type", "application/octet-stream");
    }
    headers.set("Content-Encoding", "br");
    headers.set("Cache-Control", "public, max-age=31536000, immutable");
    headers.set("Vary", "Accept-Encoding");
    headers.delete("Content-Length");

    return new Response(request.method === "HEAD" ? null : res.body, {
      status: res.status,
      statusText: res.statusText,
      headers,
      encodeBody: "manual",
    });
  },
};
