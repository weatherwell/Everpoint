-- The Community catalogue (Cloudflare D1). state: live = in the list; held = taken down by a copyright notice, waiting
-- to be looked at; removed = taken down for good, and counts against its author.
CREATE TABLE IF NOT EXISTS tracks (
  id      TEXT PRIMARY KEY,
  created INTEGER NOT NULL,          -- ms
  title   TEXT NOT NULL,
  composer TEXT NOT NULL,            -- who wrote the music
  author  TEXT,                      -- who published it, when that is somebody else
  email   TEXT NOT NULL,             -- confirmed by a code; never sent to anybody's browser, nor is the address below
  person  TEXT NOT NULL,             -- the same without what makes many addresses of one
  ip      TEXT,                      -- forgotten after KEEP_IP_DAYS
  tempo   INTEGER NOT NULL,
  bars    INTEGER NOT NULL,
  phrase  TEXT NOT NULL,             -- what PhraseLink writes
  tab     TEXT,                      -- the same as a text tab, for the piece's page on the site
  state   TEXT NOT NULL DEFAULT 'live' CHECK (state IN ('live', 'held', 'removed'))
);
CREATE INDEX IF NOT EXISTS tracks_listed ON tracks (state, created DESC);
CREATE INDEX IF NOT EXISTS tracks_person ON tracks (person, state);

-- Codes sent by email, kept for a day
CREATE TABLE IF NOT EXISTS codes (
  id      INTEGER PRIMARY KEY AUTOINCREMENT,
  created INTEGER NOT NULL,
  email   TEXT NOT NULL,
  person  TEXT NOT NULL,
  code    TEXT NOT NULL,
  tries   INTEGER NOT NULL DEFAULT 0,
  ip      TEXT NOT NULL
);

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

-- Accounts: signed in with a code by email. days = on how many different days (UTC) the app was opened signed in;
-- supporter = 1…100 for the first hundred who came back on three different days (early supporters).
CREATE TABLE IF NOT EXISTS accounts (
  person    TEXT PRIMARY KEY,
  email     TEXT NOT NULL,
  created   INTEGER NOT NULL,
  days      INTEGER NOT NULL DEFAULT 1,
  last_day  TEXT NOT NULL,           -- YYYY-MM-DD
  supporter INTEGER UNIQUE
);

-- Who is signed in where: only a hash of the key the browser keeps
CREATE TABLE IF NOT EXISTS sessions (
  hash    TEXT PRIMARY KEY,
  person  TEXT NOT NULL REFERENCES accounts (person),
  created INTEGER NOT NULL,
  seen    INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS sessions_person ON sessions (person);

-- Likes: a piece of Community (its id) or of Featured ("f:" and its key), one per account
CREATE TABLE IF NOT EXISTS likes (
  item    TEXT NOT NULL,
  person  TEXT NOT NULL,
  created INTEGER NOT NULL,
  PRIMARY KEY (item, person)
);
CREATE INDEX IF NOT EXISTS likes_person ON likes (person);

-- How many people open the app, per day: counts only (see hello in functions/api)
CREATE TABLE IF NOT EXISTS visits (
  day  TEXT NOT NULL,                -- YYYY-MM-DD, UTC
  kind TEXT NOT NULL,                -- devices, new, phones
  n    INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (day, kind)
);
