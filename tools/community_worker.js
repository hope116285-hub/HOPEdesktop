// Cloudflare Worker + KV Zero-Cost Community Message Board Backend for AuraBar Studio v2.0+
// Setup:
// 1. Create a free Cloudflare Worker + KV Namespace named "BOARD_KV" and bind it as variable BOARD_KV
// 2. Add Secret/Env Variable "ADMIN_TOKEN" (e.g. a strong password you choose for Author Replies)
// 3. Deploy this script and copy the *.workers.dev URL into AuraBar Studio -> 交流留言 -> 云端接口地址

export default {
  async fetch(request, env) {
    const corsHeaders = {
      "Access-Control-Allow-Origin": "*",
      "Access-Control-Allow-Methods": "GET, POST, OPTIONS",
      "Access-Control-Allow-Headers": "Content-Type, X-Admin-Token",
      "Content-Type": "application/json; charset=utf-8"
    };

    if (request.method === "OPTIONS") {
      return new Response(null, { status: 204, headers: corsHeaders });
    }

    const url = new URL(request.url);
    const key = "aurabar_posts_v1";

    async function loadPosts() {
      const raw = await env.BOARD_KV.get(key);
      if (!raw) return [];
      try { return JSON.parse(raw); } catch { return []; }
    }

    if (request.method === "GET" && (url.pathname === "/posts" || url.pathname === "/")) {
      const posts = await loadPosts();
      return new Response(JSON.stringify(posts), { status: 200, headers: corsHeaders });
    }

    if (request.method === "POST" && url.pathname === "/posts") {
      try {
        const body = await request.json();
        const content = String(body.content || "").trim().slice(0, 800);
        if (content.length < 2) {
          return new Response(JSON.stringify({ error: "Content too short" }), { status: 400, headers: corsHeaders });
        }
        const posts = await loadPosts();
        const item = {
          Id: crypto.randomUUID().slice(0, 8),
          Author: String(body.author || "热心用户").trim().slice(0, 32),
          Category: String(body.category || "使用交流").trim().slice(0, 16),
          Content: content,
          CreatedAtIso: new Date().toISOString().slice(0, 16).replace("T", " "),
          AuthorReply: "",
          RepliedAtIso: "",
          Pinned: false
        };
        posts.unshift(item);
        await env.BOARD_KV.put(key, JSON.stringify(posts.slice(0, 200)));
        return new Response(JSON.stringify(item), { status: 201, headers: corsHeaders });
      } catch (e) {
        return new Response(JSON.stringify({ error: "Bad request" }), { status: 400, headers: corsHeaders });
      }
    }

    if (request.method === "POST" && url.pathname === "/reply") {
      const tok = request.headers.get("X-Admin-Token") || "";
      if (!env.ADMIN_TOKEN || tok !== env.ADMIN_TOKEN) {
        return new Response(JSON.stringify({ error: "Unauthorized" }), { status: 401, headers: corsHeaders });
      }
      try {
        const body = await request.json();
        const posts = await loadPosts();
        const target = posts.find(p => p.Id === String(body.id || ""));
        if (!target) {
          return new Response(JSON.stringify({ error: "Not found" }), { status: 404, headers: corsHeaders });
        }
        target.AuthorReply = String(body.reply || "").trim().slice(0, 800);
        target.RepliedAtIso = new Date().toISOString().slice(0, 16).replace("T", " ");
        await env.BOARD_KV.put(key, JSON.stringify(posts));
        return new Response(JSON.stringify(target), { status: 200, headers: corsHeaders });
      } catch (e) {
        return new Response(JSON.stringify({ error: "Bad request" }), { status: 400, headers: corsHeaders });
      }
    }

    return new Response(JSON.stringify({ error: "Not found" }), { status: 404, headers: corsHeaders });
  }
};
