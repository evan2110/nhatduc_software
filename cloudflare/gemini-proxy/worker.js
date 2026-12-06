// Proxy Gemini API cho NhatDucSoftware.
// Google từ chối IP của Render ("User location is not supported"), nên app gửi qua Worker này
// và Worker gọi Google từ mạng Cloudflare.
const GOOGLE = "https://generativelanguage.googleapis.com";
const ALLOWED_PREFIXES = ["/v1beta/", "/upload/v1beta/"];
// Header không chuyển tiếp: Host, mã bí mật, và mọi header lộ IP/vị trí gốc của Render.
const DROP_HEADERS = [
  "host",
  "x-proxy-secret",
  "cf-connecting-ip",
  "cf-ipcountry",
  "cf-ray",
  "cf-visitor",
  "x-forwarded-for",
  "x-forwarded-proto",
  "x-real-ip",
  "true-client-ip",
];

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    if (url.pathname === "/" || url.pathname === "/health") {
      return new Response("ok", { status: 200 });
    }

    if (env.PROXY_SECRET && request.headers.get("x-proxy-secret") !== env.PROXY_SECRET) {
      return new Response("Forbidden", { status: 403 });
    }

    if (!ALLOWED_PREFIXES.some((prefix) => url.pathname.startsWith(prefix))) {
      return new Response("Not found", { status: 404 });
    }

    const headers = new Headers(request.headers);
    for (const name of DROP_HEADERS) {
      headers.delete(name);
    }

    const hasBody = !["GET", "HEAD"].includes(request.method);
    const upstream = await fetch(GOOGLE + url.pathname + url.search, {
      method: request.method,
      headers,
      body: hasBody ? request.body : undefined,
      redirect: "manual",
    });

    // Upload video là 2 bước: Google trả về URL upload trỏ thẳng về Google.
    // Đổi URL đó sang Worker để bước upload cũng đi qua proxy.
    const responseHeaders = new Headers(upstream.headers);
    const uploadUrl = responseHeaders.get("x-goog-upload-url");
    if (uploadUrl && uploadUrl.startsWith(GOOGLE)) {
      responseHeaders.set("x-goog-upload-url", url.origin + uploadUrl.slice(GOOGLE.length));
    }

    return new Response(upstream.body, {
      status: upstream.status,
      statusText: upstream.statusText,
      headers: responseHeaders,
    });
  },
};
