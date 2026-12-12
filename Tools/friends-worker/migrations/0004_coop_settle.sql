-- A closed co-op week stays as it finished (POST /v1/coop/report, "last").
--   former:     a friendship that has ended, kept for three weeks so last week's group is still the friends each player
--               had when that week closed (removing a friend on Monday no longer changes last week's total).
--   coop_final: each player's last week as it stood when late reports stopped being taken (48 hours after the week
--               ended): written once, then always answered from here.
-- For the database that already exists; schema.sql has both for a fresh one. Run once:
--   npx wrangler d1 execute crosswind-friends --remote --file migrations/0004_coop_settle.sql
CREATE TABLE IF NOT EXISTS former (
  player  INTEGER NOT NULL,             -- players.id
  friend  INTEGER NOT NULL,             -- players.id; two rows, one each way, as in friends
  added   INTEGER NOT NULL,             -- unix seconds the friendship began
  ended   INTEGER NOT NULL,             -- unix seconds it ended
  PRIMARY KEY (player, friend, ended)
) WITHOUT ROWID;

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
