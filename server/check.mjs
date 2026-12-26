// Runs the catalogue against a database in memory: node server/check.mjs
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";

const here = new URL(".", import.meta.url);
// the folder has no package.json: the script is loaded as a module from its text
const { onRequest } = await import("data:text/javascript;base64," + readFileSync(new URL("functions/api/[[path]].js", here)).toString("base64"));

const sqlite = new DatabaseSync(":memory:");
sqlite.exec(readFileSync(new URL("schema.sql", here), "utf8"));
const statement = (sql, values = []) => ({
  bind: (...v) => statement(sql, v),
  all: async () => ({ results: sqlite.prepare(sql).all(...values) }),
  first: async column => { const row = sqlite.prepare(sql).get(...values); return row ? column ? row[column] : row : null; },
  run: async () => sqlite.prepare(sql).run(...values),
});
const letters = [];
let mailWorks = true;
const complain = console.error;
console.error = (...what) => { if (mailWorks) complain(...what); };
globalThis.fetch = async (url, { body, headers }) => {
  assert.equal(url, "https://api.resend.com/emails");
  assert.equal(headers.authorization, "Bearer k");
  if (mailWorks) letters.push(JSON.parse(body));
  return new Response("{}", { status: mailWorks ? 200 : 500 });
};
const env = { COMMUNITY: "open", MAIL_KEY: "k", DB: { prepare: sql => statement(sql), batch: async list => { for (const s of list) await s.run(); } } };

async function ask(method, path, body, { ip = "1.1.1.1", origin = "https://x.test", using = env } = {}) {
  const url = new URL("https://x.test/api/" + path);
  const request = new Request(url, { method, headers: { "cf-connecting-ip": ip, ...(origin ? { origin } : {}) }, body: body ? JSON.stringify(body) : undefined });
  const after = [];
  const response = await onRequest({ request, env: using, waitUntil: p => after.push(p), params: { path: url.pathname.split("/").slice(2) } });
  await Promise.all(after);
  return { status: response.status, ...(await response.json()) };
}
const tomorrow = () => sqlite.exec("UPDATE codes SET created = created - 90000000");
// signing in: a code once, then a key
async function signIn(email, ip = "7.7.7.7") {
  tomorrow();
  assert.equal((await ask("POST", "codes", { email }, { ip })).status, 201);
  return ask("POST", "sessions", { email, code: letters.at(-1).subject.slice(0, 6) }, { ip });
}
/** Publishes the whole way: signs in with the address, then publishes with the key. */
async function publish({ email, ...body }, options) {
  const signed = await signIn(email, options?.ip);
  assert.equal(signed.status, 201);
  return ask("POST", "tracks", { ...body, token: signed.token }, options);
}
const piece = { title: "Riff", composer: "J. S. Bach", author: "Ann", email: "Ann@Mail.com", phrase: "AAAAAAAAAA", tempo: 100, bars: 4, rights: true };
const notice = { reason: "copyright", email: "owner@label.com", name: "Olga Owner", contact: "1 Street, City", work: "My Song", statements: true };
const remove = id => sqlite.prepare("UPDATE tracks SET state = 'removed' WHERE id = ?").run(id);

// closed until it is opened on purpose
assert.deepEqual(await ask("GET", "tracks", null, { using: {} }), { status: 200, open: false, tracks: [] });
assert.equal((await ask("POST", "tracks", piece, { using: { ...env, COMMUNITY: undefined } })).error, "closed");
assert.equal((await ask("POST", "codes", piece, { using: { ...env, MAIL_KEY: undefined } })).error, "closed");

// not signed in, no publishing; no code, no signing in: a wrong one, somebody else's, an old one, one tried too often, one used already
assert.equal((await ask("POST", "tracks", piece)).error, "signedout");
assert.equal((await ask("POST", "tracks", { ...piece, token: "y".repeat(43) })).error, "signedout");
assert.equal((await ask("POST", "codes", { email: "nobody" })).error, "invalid");
assert.equal((await ask("POST", "codes", piece)).status, 201);
assert.deepEqual(letters.at(-1).to, ["ann@mail.com"]);
const code = letters.at(-1).subject.slice(0, 6);
assert.match(code, /^\d{6}$/);
assert.equal((await ask("POST", "codes", piece)).error, "wait");
assert.equal((await ask("POST", "sessions", { email: "other@mail.com", code })).error, "code");
for (let i = 0; i < 5; i++) assert.equal((await ask("POST", "sessions", { email: piece.email, code: "x" })).error, "code");
assert.equal((await ask("POST", "sessions", { email: piece.email, code })).error, "code");
tomorrow();
assert.equal((await ask("POST", "codes", piece)).status, 201);
sqlite.exec("UPDATE codes SET created = created - 16 * 60000");
assert.equal((await ask("POST", "sessions", { email: piece.email, code: letters.at(-1).subject.slice(0, 6) })).error, "code");
mailWorks = false;
tomorrow();
assert.equal((await ask("POST", "codes", piece)).error, "failed");
mailWorks = true;

// published at once; the email and the address stay here
const first = await publish(piece);
assert.equal(first.status, 201);
assert.equal((await ask("POST", "sessions", { email: piece.email, code: letters.at(-1).subject.slice(0, 6) })).error, "code"); // used
const ann = (await signIn(piece.email, "1.1.1.9")).token;
assert.equal((await ask("GET", "tracks?q=bach")).tracks[0].author, "Ann");
const listed = await ask("GET", "tracks?q=rif");
assert.equal(listed.tracks.length, 1);
assert.equal((await ask("GET", "tracks?q=%25")).tracks.length, 0);
const opened = await ask("GET", "tracks/" + first.id);
assert.equal(opened.phrase, piece.phrase);
for (const seen of [listed.tracks[0], opened]) assert.ok(!("email" in seen) && !("person" in seen) && !("ip" in seen));

// refused: no statement of rights, odd values, another site
for (const wrong of [{ rights: false }, { rights: "yes" }, { title: " " }, { composer: "" }, { composer: undefined }, { title: "x".repeat(101) }, { phrase: "<script>" }, { tempo: 1.5 }])
  assert.equal((await ask("POST", "tracks", { ...piece, ...wrong, token: ann })).error, "invalid", JSON.stringify(wrong));
assert.equal((await ask("POST", "tracks", { ...piece, token: ann }, { origin: "https://evil.test" })).error, "invalid");
assert.equal((await ask("POST", "tracks", { ...piece, token: ann }, { origin: null })).error, "invalid");

// other complaints are only written down; a copyright notice has to be complete, and then works at once
assert.equal((await ask("POST", `tracks/${first.id}/report`, { reason: "spam", email: "a@b.cc", details: "ads" })).held, false);
assert.deepEqual(letters.at(-1).to, ["support@everpoint.me"]);
assert.equal(letters.at(-1).reply_to, "a@b.cc");
for (const missing of ["name", "contact", "work", "statements", "email"])
  assert.equal((await ask("POST", `tracks/${first.id}/report`, { ...notice, [missing]: undefined })).error, "invalid", missing);
assert.equal((await ask("GET", "tracks")).tracks.length, 1);
assert.equal((await ask("POST", `tracks/${first.id}/report`, notice)).held, true);
const [toUs, toAuthor] = letters.slice(-2);
assert.deepEqual([toUs.to, toUs.reply_to, toAuthor.to], [["dmca@everpoint.me"], notice.email, ["ann@mail.com"]]);
for (const part of [first.id, notice.name, notice.contact, notice.work]) assert.ok(toUs.text.includes(part), part);
for (const part of [notice.email, notice.name, notice.contact]) assert.ok(!toAuthor.text.includes(part), part);
assert.equal((await ask("GET", "tracks")).tracks.length, 0);
assert.equal((await ask("GET", "tracks/" + first.id)).error, "gone");
assert.equal((await publish({ ...piece, title: "Again" })).error, "removed");

// the first removal is a warning, the second the end, however the address is written
remove(first.id);
const second = await publish({ ...piece, phrase: "BBBBBBBBBB" });
assert.equal(second.status, 201);
remove(second.id);
assert.equal((await publish({ ...piece, email: "ANN+new@mail.com ", phrase: "CCCCCCCCCC" }, { ip: "2.2.2.2" })).error, "banned");

// limits a day
for (let i = 0; i < 3; i++) assert.equal((await publish({ ...piece, email: "b@b.bb", phrase: "DDDDDDDD" + i }, { ip: "3.3.3.3" })).status, 201);
assert.equal((await publish({ ...piece, email: "c@c.cc", phrase: "EEEEEEEE" }, { ip: "3.3.3.3" })).error, "limit");

tomorrow();
for (let i = 0; i < 5; i++) assert.equal((await ask("POST", "codes", { email: `e${i}@e.ee` }, { ip: "5.5.5.5" })).status, 201);
assert.equal((await ask("POST", "codes", { email: "e6@e.ee" }, { ip: "5.5.5.5" })).error, "limit");

// a complaint isn't lost when the email about it is
mailWorks = false;
const third = sqlite.prepare("SELECT id FROM tracks WHERE state = 'live' LIMIT 1").get().id;
assert.equal((await ask("POST", `tracks/${third}/report`, notice, { ip: "6.6.6.6" })).held, true);
mailWorks = true;

// addresses are forgotten after half a year
sqlite.prepare("UPDATE tracks SET created = 0 WHERE id = ?").run(first.id);
await publish({ ...piece, email: "d@d.dd", phrase: "FFFFFFFF" }, { ip: "4.4.4.4" });
assert.equal(sqlite.prepare("SELECT ip FROM tracks WHERE id = ?").get(first.id).ip, null);
// the account: the day counts; the first hundred on their third day are early supporters
assert.equal((await ask("POST", "sessions", { email: "z@z.zz", code: "000000" })).error, "code");
const signed = await signIn("Zed@Z.zz");
assert.equal(signed.status, 201);
assert.equal(signed.email, "zed@z.zz");
assert.equal(signed.days, 1);
assert.equal((await ask("POST", "me", { token: "x".repeat(43) })).error, "signedout");
assert.equal((await ask("POST", "me", { token: signed.token }, { origin: null })).error, "signedout");
assert.deepEqual(await ask("POST", "me", { token: signed.token }), { status: 200, email: "zed@z.zz", days: 1, supporter: null, celebrate: false });
const nextDay = () => sqlite.exec("UPDATE accounts SET last_day = '2000-01-01'");
nextDay();
assert.equal((await ask("POST", "me", { token: signed.token })).days, 2);
nextDay();
assert.deepEqual(await ask("POST", "me", { token: signed.token }), { status: 200, email: "zed@z.zz", days: 3, supporter: 1, celebrate: true });
assert.equal((await ask("POST", "me", { token: signed.token })).celebrate, false); // only once
// published with the account's address
const own = await ask("POST", "tracks", { title: "Mine", composer: "Me", phrase: "GGGGGGGGG", tempo: 90, bars: 2, rights: true, token: signed.token }, { ip: "7.7.7.7" });
assert.equal(own.status, 201);
assert.equal(sqlite.prepare("SELECT email FROM tracks WHERE id = ?").get(own.id).email, "zed@z.zz");
// a hundred and no more
sqlite.exec("WITH RECURSIVE n(value) AS (SELECT 1 UNION ALL SELECT value + 1 FROM n WHERE value < 99) INSERT INTO accounts (person, email, created, last_day, days, supporter) SELECT 'p' || value || '@x.xx', 'p' || value || '@x.xx', 0, '2000-01-01', 3, value + 1 FROM n");
const late = await signIn("late@l.ll", "8.8.8.8");
nextDay(); await ask("POST", "me", { token: late.token }); nextDay();
assert.deepEqual(await ask("POST", "me", { token: late.token }), { status: 200, email: "late@l.ll", days: 3, supporter: null, celebrate: false });
assert.equal((await ask("POST", "me/out", { token: late.token })).out, true);
assert.equal((await ask("POST", "me", { token: late.token })).error, "signedout");
// likes: signed in, one per account; Featured too; liked pieces go up
assert.equal((await ask("POST", "likes/f:FunkInE", { like: true })).error, "signedout");
assert.equal((await ask("POST", "likes/nope!", { like: true, token: signed.token })).error, "invalid");
assert.equal((await ask("POST", "likes/zzzzzzzzzz", { like: true, token: signed.token })).error, "gone");
assert.deepEqual(await ask("POST", "likes/f:FunkInE", { like: true, token: signed.token }), { status: 200, liked: true, count: 1 });
assert.deepEqual(await ask("POST", "likes/f:FunkInE", { like: true, token: signed.token }), { status: 200, liked: true, count: 1 });
const other = await signIn("other@o.oo", "9.9.9.9");
assert.equal((await ask("POST", "likes/f:FunkInE", { like: true, token: other.token })).count, 2);
assert.equal((await ask("POST", "likes/f:FunkInE", { like: false, token: other.token })).count, 1);
const older = sqlite.prepare("SELECT id FROM tracks WHERE state = 'live' ORDER BY created LIMIT 1").get().id;
sqlite.prepare("UPDATE tracks SET created = created - 86400000 WHERE id = ?").run(older);
assert.equal((await ask("POST", `likes/${older}`, { like: true, token: signed.token })).count, 1);
assert.equal((await ask("POST", `likes/${older}`, { like: true, token: other.token })).count, 2);
const ranked = (await ask("GET", "tracks")).tracks;
assert.equal(ranked[0].id, older);
assert.equal(ranked[0].likes, 2);
const seen = await ask("POST", "likes", { token: signed.token });
assert.deepEqual(seen.counts, { "f:FunkInE": 1 });
assert.deepEqual(seen.mine.sort(), [older, "f:FunkInE"].sort());
assert.deepEqual((await ask("POST", "likes", {})).mine, []);
// the daily count of people: per day, nothing else kept; it counts even where the catalogue is closed
const hello = async (body, using = env) => (await onRequest({ request: new Request("https://x.test/api/hello", { method: "POST", body: JSON.stringify(body) }), env: using, params: { path: ["hello"] } })).status;
assert.equal(await hello({ first: true, phone: true }), 204);
assert.equal(await hello({ first: false }), 204);
assert.equal(await hello({}, { DB: env.DB }), 204);
assert.equal(await hello({}, {}), 204);
const counted = Object.fromEntries(sqlite.prepare("SELECT kind, n FROM visits").all().map(r => [r.kind, r.n]));
assert.deepEqual(counted, { devices: 3, new: 1, phones: 1 });
assert.deepEqual(Object.keys(sqlite.prepare("SELECT * FROM visits LIMIT 1").get()).sort(), ["day", "kind", "n"]);
console.log("Community: all checks passed");
