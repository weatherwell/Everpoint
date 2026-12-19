// The pages of the pieces, for people who come from a search: "How to play … on guitar", the tab as text and a button
// that opens the piece in Everpoint. Featured pieces come from featured.js, Community pieces from the database.
import featured from "./featured.js";

/** "Funk in E" → "funk-in-e" */
export const slugOf = text => text.normalize("NFKD").replace(/[\u0300-\u036f]/g, "").toLowerCase()
  .replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "").slice(0, 70) || "piece";

export const featuredPieces = featured.map(p => ({ ...p, slug: slugOf(p.title) }));
export const communitySlug = track => `${track.id}-${slugOf(track.title)}`;

const escape = text => String(text ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);

/** The page; not for search engines until the site is opened to them (INDEXING = "open"). */
export function page(env, status, title, description, canonical, body) {
  const html = `<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>${escape(title)}</title>
  <meta name="description" content="${escape(description)}" />
  <link rel="canonical" href="${escape(canonical)}" />
  <meta property="og:title" content="${escape(title)}" />
  <meta property="og:description" content="${escape(description)}" />
  <meta property="og:url" content="${escape(canonical)}" />
  <meta property="og:type" content="website" />
  <link rel="icon" href="/favicon.png" />
  <link rel="stylesheet" href="/page.css" />
</head>
<body>
  <main>
    <header><img src="/favicon.png" alt="" /><a href="/">Everpoint</a><a class="more" href="/learn">All pieces</a></header>
${body}
    <footer><a href="/">Open Everpoint</a><a href="/technique">Technique</a><a href="/terms.html">Terms of Use</a><a href="/privacy.html">Privacy</a><a href="/contact.html">Contact</a></footer>
  </main>
</body>
</html>`;
  return new Response(html, { status, headers: {
    "content-type": "text/html; charset=utf-8",
    "cache-control": "public, max-age=600",
    ...(env.INDEXING === "open" ? {} : { "x-robots-tag": "noindex" }),
  } });
}

const PRACTICE = `
    <h2>How to practise it</h2>
    <ul>
      <li>Listen to it first at full speed, then play along at 60–70 %: slow and clean beats fast and messy.</li>
      <li>Loop the bars that trip you up, and turn on the metronome or the count-in.</li>
      <li>Speed up a few percent at a time: Speed up does it for you every few loops.</li>
      <li>Watch the neck: every note lights up where it is played, so you see the shapes, not only the numbers.</li>
    </ul>`;

/** One piece: its title, what it is, its facts, the button, its tab, and more to play. */
export function piecePage(env, origin, piece) {
  const by = piece.composer ?? piece.by;
  const title = piece.composer ? `How to play ${piece.title} on guitar — ${piece.composer} | Everpoint` : `How to play ${piece.title} on guitar | Everpoint`;
  const description = `${piece.title}${by ? ` (${by})` : ""}: a free guitar tab at ${piece.tempo} BPM. Play along, slow it down, loop the hard bars and see every note on the neck.`;
  const facts = [`${piece.tempo} BPM`, piece.meter, `${piece.bars} ${piece.bars === 1 ? "bar" : "bars"}`, "standard tuning"].filter(Boolean).join(" · ");
  const more = featuredPieces.filter(p => p.slug !== piece.slug).slice(0, 8)
    .map(p => `<li><a href="/learn/${p.slug}">How to play ${escape(p.title)} on guitar</a></li>`).join("\n      ");
  const body = `    <h1>How to play ${escape(piece.title)} on guitar</h1>
    <p class="date">${escape(by)}${piece.author ? ` · tab by ${escape(piece.author)}` : ""}</p>
    <p>${escape(facts)}</p>
    <p><a class="button" href="${escape(piece.open)}">Play it in Everpoint</a></p>
    <p>Everpoint plays the tab and shows every note on the guitar neck as it sounds. Free, in the browser, nothing to install.</p>
    ${piece.tab ? `<h2>Tab</h2>\n    <pre class="tab">${escape(piece.tab)}</pre>` : ""}
${PRACTICE}
    <h2>More to play</h2>
    <ul>
      ${more}
    </ul>`;
  return page(env, 200, title, description, `${origin}/learn/${piece.slug}`, body);
}

/** Every piece: Featured, then the newest of Community. */
export function indexPage(env, origin, community) {
  const list = items => items.map(p => `<li><a href="/learn/${p.slug}">${escape(p.title)}</a> <span class="date">${escape(p.by)}</span></li>`).join("\n      ");
  const body = `    <h1>Learn to play guitar: free tabs</h1>
    <p>Pieces to play along with in Everpoint: slow them down, loop the hard bars and see every note on the neck.</p>
    <h2>Featured</h2>
    <ul>
      ${list(featuredPieces)}
    </ul>
    ${community.length ? `<h2>From the Community</h2>\n    <ul>\n      ${list(community)}\n    </ul>` : ""}`;
  return page(env, 200, "Free guitar tabs to play along with | Everpoint",
    "Free guitar tabs: classical, traditional, rock, funk, jazz and exercises. Play along, slow down, loop and see every note on the neck.", `${origin}/learn`, body);
}

export const notFound = env => page(env, 404, "Not found | Everpoint", "", "", `    <h1>This piece isn't here</h1>
    <p>It may have been taken down. <a href="/learn">See all pieces</a>.</p>`);

/** The Community pieces with a page, newest first. */
export async function communityPieces(env, limit) {
  if (env.COMMUNITY !== "open" || !env.DB) return [];
  const { results } = await env.DB.prepare("SELECT id, title, composer FROM tracks WHERE state = 'live' ORDER BY created DESC LIMIT ?").bind(limit).all();
  return results.map(t => ({ slug: communitySlug(t), title: t.title, by: t.composer }));
}
