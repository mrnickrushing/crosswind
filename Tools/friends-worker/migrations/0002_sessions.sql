-- One session per signed-in device (POST /v1/register adds one, POST /v1/signout and /v1/delete remove them), so signing
-- in on a second device no longer signs the first one out, and a device can be signed out on its own. The bearer token
-- each player held before becomes their first session, so nobody is signed out by this change.
-- The same table is in schema.sql for a fresh database; this file adds it to the one that already exists.
CREATE TABLE IF NOT EXISTS sessions (
  token     TEXT PRIMARY KEY,           -- SHA-256 of the bearer token
  player    INTEGER NOT NULL,           -- players.id
  created   INTEGER NOT NULL,           -- unix seconds
  last_used INTEGER NOT NULL            -- unix seconds
);
CREATE INDEX IF NOT EXISTS sessions_player ON sessions(player);
INSERT OR IGNORE INTO sessions (token, player, created, last_used) SELECT token, id, last_seen, last_seen FROM players;
