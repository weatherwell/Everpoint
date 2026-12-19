// Every page for search engines: the app's sections, the Technique topics and every piece
import { featuredPieces, communityPieces } from "../lib/pages.js";

const TOPICS = ["principles", "guitar", "pick", "attack", "left-hand", "vibrato", "thrash-riff"];

export async function onRequest({ request, env }) {
  const origin = new URL(request.url).origin;
  const paths = ["/", "/theory", "/technique", ...TOPICS.map(t => "/technique/" + t), "/learn",
    ...featuredPieces.map(p => "/learn/" + p.slug), ...(await communityPieces(env, 5000).catch(() => [])).map(p => "/learn/" + p.slug)];
  const xml = `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${paths.map(p => `  <url><loc>${origin}${p}</loc></url>`).join("\n")}\n</urlset>\n`;
  return new Response(xml, { headers: { "content-type": "application/xml; charset=utf-8", "cache-control": "public, max-age=3600" } });
}
