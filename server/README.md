# The Community catalogue

`functions/api` runs on Cloudflare Pages next to the site (`tools/publish_web.sh` uploads both), `schema.sql` is its D1 database. `node server/check.mjs` checks it all in memory.

The test site has it open: `wrangler.dev.toml` (database `everpoint-community-dev`). The main site gets `wrangler.release.toml` (database `everpoint-community`, created with `schema.sql` on 19 Dec 2026): it opens there as soon as the project `everpoint` has the secret `MAIL_KEY`. Anywhere else it is **closed** until a project has all of these (Cloudflare dashboard → the Pages project → Settings):

1. a D1 database bound as `DB`, created with `schema.sql`;
2. the secret `MAIL_KEY`: a key of resend.com that may only send, with everpoint.me verified there (letters come from noreply@everpoint.me);
3. the variable `COMMUNITY` = `open`. Any other value closes the catalogue again at once.

Before opening it: the DMCA agent's name and address on `contact.html`.

## Looking after it

In the D1 console of the dashboard:

```sql
-- what is waiting
SELECT r.*, t.title, t.author, t.email AS author_email, t.state FROM reports r JOIN tracks t ON t.id = r.track WHERE r.done = 0;
-- the notice is justified: gone for good, counts against the author (two of these close publishing for the email)
UPDATE tracks SET state = 'removed' WHERE id = '…';
-- it isn't, or a counter-notice wasn't answered in time
UPDATE tracks SET state = 'live' WHERE id = '…';
-- dealt with
UPDATE reports SET done = 1 WHERE id = …;
```

A copyright notice comes to dmca@everpoint.me, any other report to support@everpoint.me; replying writes to the person who reported. The author is told when a piece gets hidden. What you decide afterwards is written by hand.
