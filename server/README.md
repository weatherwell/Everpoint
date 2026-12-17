# The Community catalogue

`functions/api` runs on Cloudflare Pages next to the site (`tools/publish_web.sh` uploads both), `schema.sql` is its D1 database. `node server/check.mjs` checks it all in memory.

It is **closed** until a project has both of these (Cloudflare dashboard → the Pages project → Settings):

1. a D1 database bound as `DB`, created with `schema.sql`;
2. the variable `COMMUNITY` = `open`. Any other value closes the catalogue again at once.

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

Nothing is sent by itself yet: warnings to authors and answers to notices are written by hand. Emails are not confirmed either.
