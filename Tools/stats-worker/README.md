# Crosswind play statistics

The game (`Assets/Scripts/Game/App/Telemetry.cs`) POSTs batches of anonymous events to this Worker, which checks them
and stores them in the D1 database `crosswind-stats`. Nothing can be read over HTTP; query with wrangler.

The table is shared in shape with Last Tide's, so the columns read: `step` = the guide goal id, `step_index` = its
number, `level` = stars, `location` = the airport (map id), `day` = airports sold so far, `minutes` = minutes played.

```bash
cd Tools/stats-worker
npx wrangler deploy
npx wrangler d1 execute crosswind-stats --remote --command "SELECT step_index, step, COUNT(DISTINCT user) FROM events WHERE test = 0 AND type = 'Goal.reached' GROUP BY step_index ORDER BY step_index"
```

Retention and the newer events (2026-11-15):

```bash
# Day-1 and day-7 return: players whose first sitting was N days ago, and how many came back on day 1 and day 7.
npx wrangler d1 execute crosswind-stats --remote --command "WITH first AS (SELECT user, MIN(date(received)) d0 FROM events WHERE test = 0 GROUP BY user), seen AS (SELECT DISTINCT user, date(received) d FROM events WHERE test = 0 AND type = 'Session.started') SELECT f.d0, COUNT(*) players, SUM(EXISTS(SELECT 1 FROM seen s WHERE s.user = f.user AND s.d = date(f.d0, '+1 day'))) d1, SUM(EXISTS(SELECT 1 FROM seen s WHERE s.user = f.user AND s.d = date(f.d0, '+7 day'))) d7 FROM first f GROUP BY f.d0 ORDER BY f.d0"
# Where the tutorial loses people.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT json_extract(payload, '$.\"Tutorial.step\"') step, COUNT(DISTINCT user) FROM events WHERE test = 0 AND type IN ('Tutorial.step', 'Tutorial.finished') GROUP BY step ORDER BY CAST(step AS INT)"
# How many players find each feature.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT json_extract(payload, '$.\"Feature.name\"') f, COUNT(DISTINCT user) FROM events WHERE test = 0 AND type = 'Feature.used' GROUP BY f ORDER BY 2 DESC"
```

Event types: `Session.started|paused`, `Tutorial.step|finished`, `Goal.reached`, `Stars.gained`, `Automation.first|hired`,
`Contract.finished|dropped`, `Day.closed`, `Layout.edits` (counts per sitting), `Feature.used` (once per sitting each),
`Offer.viewed`, `Ad.completed|unfinished`, `Airport.sold`, `Performance.sample`.

Added 2026-12-15 (no worker change: any `Domain.name` is accepted):

| Event | Extra keys | When |
|---|---|---|
| `Purchase.started`, `.completed`, `.cancelled`, `.failed` | `Purchase.product`, `Purchase.granted`, `Purchase.reason` (network, pending, notAllowed, alreadyOwned, productUnavailable, payment, storeProblem, storeUnavailable, other) | a real-money purchase, counted by product id and outcome only: never a price, receipt or transaction id |
| `Purchase.restorePressed`, `Purchase.restored`, `Purchase.reconciled` | `Purchase.count` | Restore purchases; purchases delivered late |
| `Ad.offered` (once a launch per reward), `Ad.requested`, `Ad.unavailable` | `Ad.reward` (boost, double_away) | rewarded adverts, beside `Ad.completed` / `Ad.unfinished` |
| `Settings.changed` | `Settings.name` (sound, music, vibration, batterySaver, statistics, reminders), `Settings.on` | a Settings switch (turning statistics off can't be counted) |
| `Rate.settingsTapped` | | Settings > RATE (the store's own prompt is `Feature.used` rate) |
| `Account.signedIn`, `Account.signedOut`, `Account.deleted` | `Account.provider` (apple, google) | the Crosswind account (friends) |
| `Data.erased` | | Settings > Erase everything (sent under the new anonymous id) |
| `Cloud.adopted`, `Cloud.offered`, `Cloud.choice` | `Cloud.stars`, `Cloud.localStars`, `Cloud.kept` (cloud, local) | the iCloud save |
| `Reminders.permission`, `Reminders.opened` | `Reminders.granted` | the notification permission answer; the game opened from a reminder |
| `Tutorial.skipped` | `Tutorial.at` | SKIP TUTORIAL / I KNOW THE ROPES (a skipped tutorial no longer sends `Tutorial.finished`) |
| `Error.caught` | `Error.message` (first 100 characters), `Error.frame` (top stack line) | an uncaught exception: each message once a sitting, ten at most; e-mail addresses, long ids and home folders blanked |

```bash
# The purchase funnel per product.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT json_extract(payload, '$.\"Purchase.product\"') product, type, COUNT(*), COUNT(DISTINCT user) FROM events WHERE test = 0 AND type LIKE 'Purchase.%' GROUP BY product, type ORDER BY product, type"
# Rewarded adverts: offered, asked for, finished, per reward.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT json_extract(payload, '$.\"Ad.reward\"') reward, type, COUNT(*) FROM events WHERE test = 0 AND type LIKE 'Ad.%' GROUP BY reward, type ORDER BY reward, type"
# Which switches players turn off.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT json_extract(payload, '$.\"Settings.name\"') name, json_extract(payload, '$.\"Settings.on\"') turned_on, COUNT(DISTINCT user) FROM events WHERE test = 0 AND type = 'Settings.changed' GROUP BY name, turned_on"
# Errors by message and place, per build.
npx wrangler d1 execute crosswind-stats --remote --command "SELECT version, json_extract(payload, '$.\"Error.message\"') m, json_extract(payload, '$.\"Error.frame\"') f, COUNT(*), COUNT(DISTINCT user) FROM events WHERE type = 'Error.caught' GROUP BY version, m, f ORDER BY version DESC, 4 DESC"
```
