// The Community catalogue: a list, publishing and complaints. Runs on Cloudflare Pages with a D1 database bound as DB.
//   GET  /api/tracks?q=…            the newest pieces, { open, tracks }
//   GET  /api/tracks/{id}           one piece with its notes
//   POST /api/codes                 send a code to an email address, to publish with
//   POST /api/tracks                publish, signed in: { token, … }
//   POST /api/tracks/{id}/report    complain; a complete copyright notice takes the piece down at once
//   POST /api/sessions              sign in with the code: { email, code } → { token, … }
//   POST /api/me                    who is signed in, { token }; counts the day: the first 100 to come on 3 days are early supporters
//   POST /api/me/out                sign out, { token }
//   POST /api/likes                 how many likes Featured has, and what this account likes: { token? } → { counts, mine }
//   POST /api/likes/{item}          like or unlike, signed in: { token, like } → { liked, count }; item = a track's id or "f:" + a Featured key
// Nothing is checked before it is published. Without a database and the key for sending
// emails (MAIL_KEY, of resend.com), or unless COMMUNITY is "open", the catalogue is closed.
const PAGE = 50, PUBLISH_PER_DAY = 3, REPORTS_PER_DAY = 10, STRIKES = 2, KEEP_IP_DAYS = 180, BODY = 40000;
const CODE_MINUTES = 15, CODE_TRIES = 5, CODES_PER_DAY = 5;
// the free plan of resend.com sends 100 emails a day: some are left for complaints. A paid plan: set MAIL_PER_DAY.
const codesPerDay = env => Number(env.MAIL_PER_DAY) > 0 ? Number(env.MAIL_PER_DAY) : 70;
const SUPPORTERS = 100, SUPPORTER_DAYS = 3, SESSION_DAYS = 365;
const FROM = "Everpoint <noreply@everpoint.me>", COPYRIGHT = "dmca@everpoint.me", SUPPORT = "support@everpoint.me";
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
/** The person behind an address: a+1@x and a+2@x are one, and so are a.b@gmail.com and ab@gmail.com. */
function person(email) {
  let [name, host] = email.split("@");
  name = name.split("+")[0];
  if (host === "googlemail.com") host = "gmail.com";
  return (host === "gmail.com" ? name.replaceAll(".", "") : name) + "@" + host;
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

async function send(env, to, subject, text, replyTo) {
  const response = await fetch("https://api.resend.com/emails", {
    method: "POST",
    headers: { authorization: "Bearer " + env.MAIL_KEY, "content-type": "application/json" },
    body: JSON.stringify({ from: FROM, to: [to], subject, text, ...(replyTo ? { reply_to: replyTo } : {}) }),
  });
  if (!response.ok) throw new Error("Email not sent: " + response.status + " " + (await response.text()).slice(0, 300));
}

async function sendCode(db, env, request, ip, now) {
  const email = mail((await bodyOf(request))?.email);
  if (!email) return refuse("invalid", 400);
  await db.prepare("DELETE FROM codes WHERE created < ?").bind(now - DAY).run();
  const sent = await db.prepare("SELECT COUNT(*) AS n, SUM(person = ?1 OR ip = ?2) AS own, MAX(CASE WHEN person = ?1 THEN created END) AS last FROM codes").bind(person(email), ip).first();
  if (sent.last > now - 60000) return refuse("wait", 429);
  if (sent.own >= CODES_PER_DAY || sent.n >= codesPerDay(env)) return refuse("limit", 429);
  const code = String(crypto.getRandomValues(new Uint32Array(1))[0] % 1000000).padStart(6, "0");
  await db.prepare("INSERT INTO codes (created, email, person, code, ip) VALUES (?, ?, ?, ?, ?)").bind(now, email, person(email), code, ip).run();
  await send(env, email, `${code} is your Everpoint code`,
    `Your Everpoint code: ${code}\n\nIt works for ${CODE_MINUTES} minutes. If you didn't ask for it, ignore this email: nobody can sign in or publish without it.\n`);
  return answer({ sent: true }, 201);
}

/** Whether this is the last code sent to the address; every question counts as a try. */
async function codeFits(db, email, code, now) {
  const row = await db.prepare("UPDATE codes SET tries = tries + 1 WHERE id = (SELECT id FROM codes WHERE email = ?1 ORDER BY id DESC LIMIT 1) AND created > ?2 AND tries < ?3 RETURNING code")
    .bind(email, now - CODE_MINUTES * 60000, CODE_TRIES).first();
  return row !== null && row.code === code;
}

/** How far up a piece goes: likes lift it, age lets it sink, so the liked rise and a new one still gets seen. */
const rank = (likes, created, now) => (likes + 1) / Math.pow((now - created) / DAY + 1, 1.2);

async function list(db, url, now) {
  const q = (url.searchParams.get("q") ?? "").trim().slice(0, 60);
  const like = "%" + q.replace(/[\\%_]/g, "\\$&") + "%";
  const { results } = await db.prepare(
    `SELECT id, created, title, composer, author, tempo, bars, (SELECT COUNT(*) FROM likes WHERE item = tracks.id) AS likes FROM tracks
     WHERE state = 'live' AND (title LIKE ?1 ESCAPE '\\' OR composer LIKE ?1 ESCAPE '\\' OR author LIKE ?1 ESCAPE '\\') ORDER BY created DESC LIMIT ?2`)
    .bind(like, PAGE * 4).all();
  results.sort((a, b) => rank(b.likes, b.created, now) - rank(a.likes, a.created, now));
  return answer({ open: true, tracks: results.slice(0, PAGE) });
}

const ITEM = /^(f:[A-Za-z0-9]{1,40}|[A-Za-z0-9]{10})$/;

async function likes(db, request, now) {
  const body = await bodyOf(request);
  if (!body) return refuse("invalid", 400);
  const account = body.token ? await signedIn(db, body.token, now) : null;
  const { results: counts } = await db.prepare("SELECT item, COUNT(*) AS n FROM likes WHERE item LIKE 'f:%' GROUP BY item").all();
  const mine = account ? (await db.prepare("SELECT item FROM likes WHERE person = ?").bind(account.person).all()).results.map(r => r.item) : [];
  return answer({ counts: Object.fromEntries(counts.map(r => [r.item, r.n])), mine });
}

async function likeOne(db, request, item, now) {
  const body = await bodyOf(request);
  if (!body || !ITEM.test(item) || typeof body.like !== "boolean") return refuse("invalid", 400);
  const account = await signedIn(db, body.token, now);
  if (!account) return refuse("signedout", 403);
  if (!item.startsWith("f:") && !await db.prepare("SELECT id FROM tracks WHERE id = ? AND state = 'live'").bind(item).first()) return refuse("gone", 404);
  if (body.like) await db.prepare("INSERT OR IGNORE INTO likes (item, person, created) VALUES (?, ?, ?)").bind(item, account.person, now).run();
  else await db.prepare("DELETE FROM likes WHERE item = ? AND person = ?").bind(item, account.person).run();
  const count = await db.prepare("SELECT COUNT(*) AS n FROM likes WHERE item = ?").bind(item).first("n");
  return answer({ liked: body.like, count });
}

async function publish(db, request, ip, now) {
  const body = await bodyOf(request);
  if (!body) return refuse("invalid", 400);
  // only signed in: the account's address is the one the piece is kept with
  const account = await signedIn(db, body.token, now);
  if (!account) return refuse("signedout", 403);
  const title = line(body.title, 100), composer = line(body.composer, 60), author = body.author ? line(body.author, 40) : null, email = account.email;
  if (!title || !composer || (body.author && !author) || !email || body.rights !== true || !whole(body.tempo, 20, 400) || !whole(body.bars, 1, 4000)
    || typeof body.phrase !== "string" || !/^[A-Za-z0-9_-]{8,7000}$/.test(body.phrase)) return refuse("invalid", 400);
  const who = person(email);

  await db.prepare("UPDATE tracks SET ip = NULL WHERE ip IS NOT NULL AND created < ?").bind(now - KEEP_IP_DAYS * DAY).run();
  await db.prepare("UPDATE reports SET ip = NULL WHERE ip IS NOT NULL AND created < ?").bind(now - KEEP_IP_DAYS * DAY).run();

  const strikes = await db.prepare("SELECT COUNT(*) AS n FROM tracks WHERE person = ? AND state = 'removed'").bind(who).first("n");
  if (strikes >= STRIKES) return refuse("banned", 403);
  const today = await db.prepare("SELECT COUNT(*) AS n FROM tracks WHERE created > ?1 AND (person = ?2 OR ip = ?3)").bind(now - DAY, who, ip).first("n");
  if (today >= PUBLISH_PER_DAY) return refuse("limit", 429);
  // what was taken down doesn't come back under another name
  if (await db.prepare("SELECT id FROM tracks WHERE phrase = ? AND state <> 'live'").bind(body.phrase).first()) return refuse("removed", 403);

  const id = newId();
  // the notes as text, for the piece's page: only tab characters, so it can't carry anything else
  const tab = typeof body.tab === "string" && body.tab.length <= 16000 ? body.tab.replace(/[^\p{L}\p{N} \n|\-–—()\/~^.,:'’!?#&+*<>=…♯♭%]/gu, "") : null;
  await db.prepare("INSERT INTO tracks (id, created, title, composer, author, email, person, ip, tempo, bars, phrase, tab) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)")
    .bind(id, now, title, composer, author, email, who, ip, body.tempo, body.bars, body.phrase, tab).run();
  return answer({ id }, 201);
}

async function report(db, env, request, id, ip, now, later) {
  const body = await bodyOf(request);
  if (!body) return refuse("invalid", 400);
  const email = mail(body.email), details = body.details ? line(body.details, 2000) : null;
  const copyright = body.reason === "copyright";
  const name = copyright ? line(body.name, 100, 3) : null, contact = copyright ? line(body.contact, 300, 5) : null, work = copyright ? line(body.work, 300, 2) : null;
  if (!email || !["copyright", "spam", "other"].includes(body.reason) || (body.details && !details)
    || (copyright ? !name || !contact || !work || body.statements !== true : !details)) return refuse("invalid", 400);

  const track = await db.prepare("SELECT id, title, composer, author, email FROM tracks WHERE id = ? AND state = 'live'").bind(id).first();
  if (!track) return refuse("gone", 404);
  const today = await db.prepare("SELECT COUNT(*) AS n FROM reports WHERE created > ? AND ip = ?").bind(now - DAY, ip).first("n");
  if (today >= REPORTS_PER_DAY) return refuse("limit", 429);
  await db.prepare("INSERT INTO reports (created, track, reason, email, name, contact, work, details, ip) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)")
    .bind(now, id, body.reason, email, name, contact, work, details, ip).run();
  if (copyright) await db.prepare("UPDATE tracks SET state = 'held' WHERE id = ? AND state = 'live'").bind(id).run();
  // the complaint is written down already: an email that fails doesn't lose it
  later(tell(env, track, { reason: body.reason, email, name, contact, work, details, link: new URL("/#t=" + id, request.url).href }));
  return answer({ held: copyright }, 201);
}

/** Tells us about a complaint and, when it has hidden the piece, its author too. */
async function tell(env, track, r) {
  const copyright = r.reason === "copyright", piece = `"${track.title}" (${track.composer})`;
  const letters = [send(env, copyright ? COPYRIGHT : SUPPORT, `${copyright ? "Copyright notice" : "Report: " + r.reason}: ${track.title}`, [
    copyright ? "A copyright notice has come. The piece is hidden until you decide (see server/README.md)." : "A report has come. The piece is still in the list.",
    "", `Piece: ${piece}`, `Number: ${track.id}`, `Link: ${r.link}`, `Published by: ${track.author ?? track.composer}, ${track.email}`,
    "", `From: ${r.name ? r.name + ", " : ""}${r.email}`, ...(copyright ? [`Address and phone: ${r.contact}`, `Infringed work: ${r.work}`, "Both statements are confirmed, signed by the name above."] : []),
    "", `Details: ${r.details ?? "none"}`, "", "Reply to this email to write to the person who reported."].join("\n"), r.email)];
  if (copyright) letters.push(send(env, track.email, `Your piece ${piece} is hidden after a copyright notice`, [
    `We have received a copyright notice about ${piece}, which you published in Everpoint Community. It is hidden while we look at the notice.`,
    "", `The notice says it infringes: ${r.work}`,
    "", "If the notice is justified, the piece will be removed and count as a warning. After a second removal you can no longer publish.",
    "", `If it is a mistake, reply to this email. What a counter-notice needs: ${new URL("/terms.html#community", r.link).href}`].join("\n"), COPYRIGHT));
  for (const result of await Promise.allSettled(letters)) if (result.status === "rejected") console.error(result.reason);
}

const DAY_ONLY = now => new Date(now).toISOString().slice(0, 10);

async function hashOf(token) {
  const bytes = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(token)));
  return Array.from(bytes, b => b.toString(16).padStart(2, "0")).join("");
}

/** The account a key belongs to, or null; a key unused for a year has expired. */
async function signedIn(db, token, now) {
  if (typeof token !== "string" || !/^[A-Za-z0-9_-]{40,60}$/.test(token)) return null;
  const hash = await hashOf(token);
  const row = await db.prepare("SELECT a.* FROM sessions s JOIN accounts a ON a.person = s.person WHERE s.hash = ? AND s.seen > ?").bind(hash, now - SESSION_DAYS * DAY).first();
  if (row) await db.prepare("UPDATE sessions SET seen = ? WHERE hash = ?").bind(now, hash).run();
  return row;
}

const accountOf = (a, celebrate = false) => ({ email: a.email, days: a.days, supporter: a.supporter ?? null, celebrate });

async function signIn(db, request, now) {
  const body = await bodyOf(request);
  const email = mail(body?.email);
  if (!email || typeof body.code !== "string") return refuse("invalid", 400);
  if (!await codeFits(db, email, body.code.trim(), now)) return refuse("code", 403);
  await db.prepare("UPDATE codes SET tries = ? WHERE email = ?").bind(CODE_TRIES, email).run(); // used
  const who = person(email);
  await db.prepare("INSERT INTO accounts (person, email, created, last_day) VALUES (?1, ?2, ?3, ?4) ON CONFLICT (person) DO UPDATE SET email = ?2")
    .bind(who, email, now, DAY_ONLY(now)).run();
  const token = btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(32)))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  await db.prepare("INSERT INTO sessions (hash, person, created, seen) VALUES (?, ?, ?, ?)").bind(await hashOf(token), who, now, now).run();
  const account = await db.prepare("SELECT * FROM accounts WHERE person = ?").bind(who).first();
  return answer({ token, ...accountOf(account) }, 201);
}

/** Who is signed in; a new day counts, and on the third one the first hundred become early supporters. */
async function me(db, request, now, out) {
  const body = await bodyOf(request);
  let account = body ? await signedIn(db, body.token, now) : null;
  if (!account) return refuse("signedout", 403);
  if (out) {
    await db.prepare("DELETE FROM sessions WHERE hash = ?").bind(await hashOf(body.token)).run();
    return answer({ out: true });
  }
  let celebrate = false;
  const today = DAY_ONLY(now);
  if (account.last_day !== today) {
    await db.prepare("UPDATE accounts SET days = days + 1, last_day = ? WHERE person = ? AND last_day <> ?").bind(today, account.person, today).run();
    account = { ...account, days: account.days + 1, last_day: today };
  }
  if (account.supporter === null && account.days >= SUPPORTER_DAYS) {
    // the next number, while there are numbers left: UNIQUE keeps two at once from getting the same one
    const row = await db.prepare(`UPDATE accounts SET supporter = (SELECT COALESCE(MAX(supporter), 0) + 1 FROM accounts) WHERE person = ? AND supporter IS NULL
      AND (SELECT COUNT(*) FROM accounts WHERE supporter IS NOT NULL) < ? RETURNING supporter`).bind(account.person, SUPPORTERS).first().catch(() => null);
    if (row) ({ supporter: account.supporter } = row), celebrate = true;
  }
  return answer(accountOf(account, celebrate));
}

// How many people open the app: one call a day from each browser, counted per day and nothing else kept (no
// address, no cookie, no id). "devices": browsers that opened it that day; "new": of them, the first time ever;
// "phones": of them, on a phone.
async function hello(db, request) {
  const body = await request.json().catch(() => ({}));
  const day = new Date().toISOString().slice(0, 10);
  const kinds = ["devices", ...(body.first === true ? ["new"] : []), ...(body.phone === true ? ["phones"] : [])];
  await db.batch(kinds.map(kind => db.prepare("INSERT INTO visits (day, kind, n) VALUES (?, ?, 1) ON CONFLICT (day, kind) DO UPDATE SET n = n + 1").bind(day, kind)));
  return new Response(null, { status: 204 });
}

export async function onRequest({ request, env, params, waitUntil }) {
  const path = params.path ?? [], get = request.method === "GET", post = request.method === "POST";
  if (post && path.length === 1 && path[0] === "hello") {
    if (!env.DB) return new Response(null, { status: 204 });
    try { return await hello(env.DB, request); } catch (error) { console.error(error); return new Response(null, { status: 204 }); }
  }
  const codes = path.length === 1 && path[0] === "codes" && post;
  const sessions = path.length === 1 && path[0] === "sessions" && post;
  const mine = post && path[0] === "me" && (path.length === 1 || (path.length === 2 && path[1] === "out"));
  const liking = post && path[0] === "likes" && path.length <= 2;
  if (path[0] !== "tracks" && !codes && !sessions && !mine && !liking || path.length > 3 || !(get || post)) return refuse("unknown", 404);
  const db = env.COMMUNITY === "open" && env.MAIL_KEY ? env.DB : null;
  if (!db) return get && path.length === 1 ? answer({ open: false, tracks: [] }) : refuse("closed", 503);
  const ip = request.headers.get("cf-connecting-ip") ?? "", now = Date.now();
  try {
    if (codes) return await sendCode(db, env, request, ip, now);
    if (sessions) return await signIn(db, request, now);
    if (mine) return await me(db, request, now, path.length === 2);
    if (liking) return path.length === 1 ? await likes(db, request, now) : await likeOne(db, request, path[1], now);
    if (path.length === 1) return get ? await list(db, new URL(request.url), now) : await publish(db, request, ip, now);
    if (path.length === 2 && get) {
      const track = await db.prepare("SELECT id, created, title, composer, author, tempo, bars, phrase FROM tracks WHERE id = ? AND state = 'live'").bind(path[1]).first();
      return track ? answer(track) : refuse("gone", 404);
    }
    if (path.length === 3 && path[2] === "report" && post) return await report(db, env, request, path[1], ip, now, waitUntil);
    return refuse("unknown", 404);
  } catch (error) {
    console.error(error);
    return refuse("failed", 500);
  }
}
