// /learn: every piece; /learn/{slug}: one piece (see lib/pages.js)
import { featuredPieces, communitySlug, piecePage, indexPage, notFound, communityPieces } from "../../lib/pages.js";

export async function onRequest({ request, env, params }) {
  if (request.method !== "GET" && request.method !== "HEAD") return new Response(null, { status: 405 });
  const origin = new URL(request.url).origin;
  const slug = (params.slug ?? [])[0];
  try {
    if (!slug) return indexPage(env, origin, await communityPieces(env, 100));
    const piece = featuredPieces.find(p => p.slug === slug);
    if (piece) return piecePage(env, origin, { ...piece, open: "/#p=" + piece.link });
    // Community: "{id}-{title}"; an old title in the address still finds it, and is sent on to the right one
    const id = slug.slice(0, 10);
    if (!/^[A-Za-z0-9]{10}$/.test(id) || env.COMMUNITY !== "open" || !env.DB) return notFound(env);
    const track = await env.DB.prepare("SELECT id, title, composer, author, tempo, bars, tab FROM tracks WHERE id = ? AND state = 'live'").bind(id).first();
    if (!track) return notFound(env);
    const right = communitySlug(track);
    if (right !== slug) return Response.redirect(`${origin}/learn/${right}`, 301);
    return piecePage(env, origin, { ...track, slug: right, open: "/#t=" + track.id });
  } catch (error) {
    console.error(error);
    return notFound(env);
  }
}
