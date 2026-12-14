-- Crosswind friends: one row per signed-in player and one row per direction of a friendship. No IP addresses, no
-- emails, no raw account ids: `account` and `token` are SHA-256 hashes. The only free text is the display name.
CREATE TABLE IF NOT EXISTS players (
  id        INTEGER PRIMARY KEY AUTOINCREMENT,
  account   TEXT NOT NULL UNIQUE,       -- SHA-256 of the Apple or Google user id (the verified identity token's subject)
  token     TEXT NOT NULL UNIQUE,       -- SHA-256 of the first session's token (sessions holds every device's)
  code      TEXT NOT NULL UNIQUE,       -- 6-character friend code
  name      TEXT NOT NULL,              -- display name, cleaned by the worker
  map       TEXT NOT NULL DEFAULT '',   -- the airport (map id)
  stars     INTEGER NOT NULL DEFAULT 0,
  flights   INTEGER NOT NULL DEFAULT 0, -- flights handled
  icon      INTEGER NOT NULL DEFAULT 0, -- the picture chosen (a number into the game's own set; migration 0005)
  created   INTEGER NOT NULL,           -- unix seconds
  last_seen INTEGER NOT NULL            -- unix seconds
);

CREATE TABLE IF NOT EXISTS friends (
  player  INTEGER NOT NULL,             -- players.id
  friend  INTEGER NOT NULL,             -- players.id; a friendship is two rows, one each way
  added   INTEGER NOT NULL,             -- unix seconds
  PRIMARY KEY (player, friend)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS friends_friend ON friends(friend);

-- A player who blocked another (both ways, a block keeps either from adding the other again).
CREATE TABLE IF NOT EXISTS blocks (
  player  INTEGER NOT NULL,             -- players.id of who blocked
  blocked INTEGER NOT NULL,             -- players.id of who was blocked
  added   INTEGER NOT NULL,             -- unix seconds
  PRIMARY KEY (player, blocked)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS blocks_blocked ON blocks(blocked);

-- Reports for the developer to review: who reported whom and the display name shown at the time.
CREATE TABLE IF NOT EXISTS reports (
  reporter INTEGER NOT NULL,            -- players.id
  reported INTEGER NOT NULL,            -- players.id
  name     TEXT NOT NULL,               -- the reported player's display name when reported
  added    INTEGER NOT NULL,            -- unix seconds
  PRIMARY KEY (reporter, reported)
) WITHOUT ROWID;

-- The co-op week: a player's passengers in one week (POST /v1/coop/report; added by migrations/0001_coop.sql).
CREATE TABLE IF NOT EXISTS coop (
  player     INTEGER NOT NULL,          -- players.id
  week       INTEGER NOT NULL,          -- the game's week (Sim.Week: (days since 1970 + 3) / 7, rounded down)
  passengers INTEGER NOT NULL,          -- passengers handled that week, as the game counts them
  updated    INTEGER NOT NULL,          -- unix seconds
  streak     INTEGER NOT NULL DEFAULT 0, -- the longest run of on-time departures that week (migrations/0003_coop_streak.sql)
  PRIMARY KEY (player, week)
) WITHOUT ROWID;

-- One session per signed-in device: the bearer token's SHA-256 (see migrations/0002_sessions.sql).
-- A friendship that has ended, kept three weeks: last week's co-op group is the friends each player had when that
-- week closed (migrations/0004_coop_settle.sql).
CREATE TABLE IF NOT EXISTS former (
  player  INTEGER NOT NULL,             -- players.id
  friend  INTEGER NOT NULL,             -- players.id; two rows, one each way, as in friends
  added   INTEGER NOT NULL,             -- unix seconds the friendship began
  ended   INTEGER NOT NULL,             -- unix seconds it ended
  PRIMARY KEY (player, friend, ended)
) WITHOUT ROWID;

-- Each player's last co-op week as it stood when late reports stopped being taken: written once, then final.
CREATE TABLE IF NOT EXISTS coop_final (
  player        INTEGER NOT NULL,       -- players.id
  week          INTEGER NOT NULL,
  mine          INTEGER NOT NULL,
  total         INTEGER NOT NULL,
  members       INTEGER NOT NULL,
  streak        INTEGER NOT NULL,
  friend_streak INTEGER NOT NULL,
  settled       INTEGER NOT NULL,       -- unix seconds
  PRIMARY KEY (player, week)
) WITHOUT ROWID;

CREATE TABLE IF NOT EXISTS sessions (
  token     TEXT PRIMARY KEY,           -- SHA-256 of the bearer token
  player    INTEGER NOT NULL,           -- players.id
  created   INTEGER NOT NULL,           -- unix seconds
  last_used INTEGER NOT NULL            -- unix seconds
);
CREATE INDEX IF NOT EXISTS sessions_player ON sessions(player);
CREATE TABLE IF NOT EXISTS apple_handoff (state TEXT PRIMARY KEY, id_token TEXT NOT NULL, name TEXT NOT NULL DEFAULT '', made INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS apple_web (account TEXT PRIMARY KEY, refresh TEXT NOT NULL, made INTEGER NOT NULL, doomed INTEGER);
