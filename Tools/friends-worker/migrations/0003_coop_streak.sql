-- The co-op week's second half: each player's longest run of on-time departures that week (Sim.Coop, the joint
-- tiers). For the database that already exists; schema.sql has the column for a fresh one. Run once:
--   npx wrangler d1 execute crosswind-friends --remote --file migrations/0003_coop_streak.sql
ALTER TABLE coop ADD COLUMN streak INTEGER NOT NULL DEFAULT 0;
