-- Sign in with Apple on Android (through Apple's web page). apple_handoff holds Apple's identity token for at most ten
-- minutes, until the game that started the sign-in claims it with the secret only it holds (the row is keyed by that
-- secret's SHA-256, which is also the state Apple echoed); a claimed or stale row is deleted. apple_web keeps, per
-- account (the same hash as players.account), the refresh token Apple issued to the Services ID, only so deleting the
-- account can revoke Sign in with Apple (Apple's account-deletion rule); it goes with the account. doomed: when a deletion's revoke failed (Apple
-- unreachable); a daily job tries again for thirty days from then.
CREATE TABLE IF NOT EXISTS apple_handoff (state TEXT PRIMARY KEY, id_token TEXT NOT NULL, name TEXT NOT NULL DEFAULT '', made INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS apple_web (account TEXT PRIMARY KEY, refresh TEXT NOT NULL, made INTEGER NOT NULL, doomed INTEGER);
