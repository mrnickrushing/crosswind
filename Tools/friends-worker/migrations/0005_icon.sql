-- The picture a player chose for their account: one of the faces the game ships (FriendRules.Faces), by number.
ALTER TABLE players ADD COLUMN icon INTEGER NOT NULL DEFAULT 0;
