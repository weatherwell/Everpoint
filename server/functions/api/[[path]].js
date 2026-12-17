// The Community catalogue: a list, publishing and complaints. Runs on Cloudflare Pages with a D1 database bound as DB.
//   GET  /api/tracks?q=…            the newest pieces, { open, tracks }
//   GET  /api/tracks/{id}           one piece with its notes
//   POST /api/tracks                publish
//   POST /api/tracks/{id}/report    complain; a complete copyright notice takes the piece down at once
// Nothing is checked before it is published. Without a database, or unless COMMUNITY is "open", the catalogue is closed.
const PAGE = 50, PUBLISH_PER_DAY = 10, REPORTS_PER_DAY = 10, STRIKES = 2, KEEP_IP_DAYS = 180, BODY = 20000;
const DAY = 86400000;

const answer = (body, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", "x-robots-tag": "noindex" } });
const refuse = (error, status) => answer({ error }, status);

/** One line of text of a length within the limits, or null. */
function line(value, max, min = 1) {
  if (typeof value !== "string") return null;
  const text = value.replace(/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]+/gu, " ").trim();
  return text.length >= min && text.length <= max ? text : null;
}
function mail(value) {
  const text = line(value, 200)?.toLowerCase();
  return text && /^[^\s@<>"]+@[^\s@<>"]+\.[^\s@<>".]{2,}$/.test(text) ? text : null;
}
const whole = (value, min, max) => Number.isInteger(value) && value >= min && value <= max;

function newId() {
  const letters = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
  return Array.from(crypto.getRandomValues(new Uint8Array(10)), b => letters[b % letters.length]).join("");
}

async function bodyOf(request) {
  const origin = request.headers.get("origin"); // only our own page may post
  if (!origin || new URL(origin).host !== new URL(request.url).host) return null;
  const text = await request.text();
  if (text.length > BODY) return null;
  try { const body = JSON.parse(text); return body && typeof body === "object" ? body : null; } catch { return null; }
}

async function list(db, url) {
  const q = (url.searchParams.get("q") ?? "").trim().slice(0, 60);
  const like = "%" + q.replace(/[\\%_]/g, "\\$&") + "%";
  const { results } = await db.prepare(
    "SELECT id, created, title, author, tempo, bars FROM tracks WHERE state = 'live' AND (title LIKE ?1 ESCAPE '\\' OR author LIKE ?1 ESCAPE '\\') ORDER BY created DESC LIMIT ?2")
    .bind(like, PAGE).all();
  return answer({ open: true, tracks: results });
}

async function publish(db, request, ip, now) {
  const body = await bodyOf(request);
  if (!body) return refuse("invalid", 400);
  const title = line(body.title, 100), author = line(body.author, 40), email = mail(body.email);
  if (!title || !author || !email || body.rights !== true || !whole(body.tempo, 20, 400) || !whole(body.bars, 1, 4000)
    || typeof body.phrase !== "string" || !/^[A-Za-z0-9_-]{8,7000}$/.test(body.phrase)) return refuse("invalid", 400);

  await db.prepare("UPDATE tracks SET ip = NULL WHERE ip IS NOT NULL AND created < ?").bind(now - KEEP_IP_DAYS * DAY).run();
  await db.prepare("UPDATE reports SET ip = NULL WHERE ip IS NOT NULL AND created < ?").bind(now - KEEP_IP_DAYS * DAY).run();

  const strikes = await db.prepare("SELECT COUNT(*) AS n FROM tracks WHERE email = ? AND state = 'removed'").bind(email).first("n");
  if (strikes >= STRIKES) return refuse("banned", 403);
  const today = await db.prepare("SELECT COUNT(*) AS n FROM tracks WHERE created > ?1 AND (email = ?2 OR ip = ?3)").bind(now - DAY, email, ip).first("n");
  if (today >= PUBLISH_PER_DAY) return refuse("limit", 429);
  // what was taken down doesn't come back under another name
  if (await db.prepare("SELECT id FROM tracks WHERE phrase = ? AND state <> 'live'").bind(body.phrase).first()) return refuse("removed", 403);

  const id = newId();
  await db.prepare("INSERT INTO tracks (id, created, title, author, email, ip, tempo, bars, phrase) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)")
    .bind(id, now, title, author, email, ip, body.tempo, body.bars, body.phrase).run();
  return answer({ id }, 201);
}

async function report(db, request, id, ip, now) {
  const body = await bodyOf(request);
  if (!body) return refuse("invalid", 400);
  const email = mail(body.email), details = body.details ? line(body.details, 2000) : null;
  const copyright = body.reason === "copyright";
  const name = copyright ? line(body.name, 100, 3) : null, contact = copyright ? line(body.contact, 300, 5) : null, work = copyright ? line(body.work, 300, 2) : null;
  if (!email || !["copyright", "spam", "other"].includes(body.reason) || (body.details && !details)
    || (copyright ? !name || !contact || !work || body.statements !== true : !details)) return refuse("invalid", 400);

  if (!await db.prepare("SELECT id FROM tracks WHERE id = ? AND state = 'live'").bind(id).first()) return refuse("gone", 404);
  const today = await db.prepare("SELECT COUNT(*) AS n FROM reports WHERE created > ? AND ip = ?").bind(now - DAY, ip).first("n");
  if (today >= REPORTS_PER_DAY) return refuse("limit", 429);
  await db.prepare("INSERT INTO reports (created, track, reason, email, name, contact, work, details, ip) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)")
    .bind(now, id, body.reason, email, name, contact, work, details, ip).run();
  if (copyright) await db.prepare("UPDATE tracks SET state = 'held' WHERE id = ? AND state = 'live'").bind(id).run();
  return answer({ held: copyright }, 201);
}

export async function onRequest({ request, env, params }) {
  const path = params.path ?? [], get = request.method === "GET", post = request.method === "POST";
  if (path[0] !== "tracks" || path.length > 3 || !(get || post)) return refuse("unknown", 404);
  const db = env.COMMUNITY === "open" ? env.DB : null;
  if (!db) return get && path.length === 1 ? answer({ open: false, tracks: [] }) : refuse("closed", 503);
  const ip = request.headers.get("cf-connecting-ip") ?? "", now = Date.now();
  try {
    if (path.length === 1) return get ? await list(db, new URL(request.url)) : await publish(db, request, ip, now);
    if (path.length === 2 && get) {
      const track = await db.prepare("SELECT id, created, title, author, tempo, bars, phrase FROM tracks WHERE id = ? AND state = 'live'").bind(path[1]).first();
      return track ? answer(track) : refuse("gone", 404);
    }
    if (path.length === 3 && path[2] === "report" && post) return await report(db, request, path[1], ip, now);
    return refuse("unknown", 404);
  } catch (error) {
    console.error(error);
    return refuse("failed", 500);
  }
}
