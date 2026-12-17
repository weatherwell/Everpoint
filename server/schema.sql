-- The Community catalogue (Cloudflare D1). state: live = in the list; held = taken down by a copyright notice, waiting
-- to be looked at; removed = taken down for good, and counts against its author.
CREATE TABLE IF NOT EXISTS tracks (
  id      TEXT PRIMARY KEY,
  created INTEGER NOT NULL,          -- ms
  title   TEXT NOT NULL,
  author  TEXT NOT NULL,             -- the name shown
  email   TEXT NOT NULL,             -- never sent to anybody's browser, nor is the address below
  ip      TEXT,                      -- forgotten after KEEP_IP_DAYS
  tempo   INTEGER NOT NULL,
  bars    INTEGER NOT NULL,
  phrase  TEXT NOT NULL,             -- what PhraseLink writes
  state   TEXT NOT NULL DEFAULT 'live' CHECK (state IN ('live', 'held', 'removed'))
);
CREATE INDEX IF NOT EXISTS tracks_listed ON tracks (state, created DESC);
CREATE INDEX IF NOT EXISTS tracks_email ON tracks (email, state);

CREATE TABLE IF NOT EXISTS reports (
  id      INTEGER PRIMARY KEY AUTOINCREMENT,
  created INTEGER NOT NULL,
  track   TEXT NOT NULL REFERENCES tracks (id),
  reason  TEXT NOT NULL CHECK (reason IN ('copyright', 'spam', 'other')),
  email   TEXT NOT NULL,
  name    TEXT, contact TEXT, work TEXT,   -- a copyright notice has all three and both statements
  details TEXT,
  ip      TEXT,
  done    INTEGER NOT NULL DEFAULT 0
);
