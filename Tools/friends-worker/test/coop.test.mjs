// The co-op week endpoint against a real SQLite database (node:sqlite, Node 22.5+) behind a small stand-in for D1's
// prepare/bind/first/run/all/batch. Nothing here talks to Cloudflare. Run: node --test   (in Tools/friends-worker)
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../worker.js";
import { appleToken } from "./apple.mjs";

const here = new URL("..", import.meta.url);

function fakeD1() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("schema.sql", here), "utf8"));
  db.exec(readFileSync(new URL("migrations/0001_coop.sql", here), "utf8"));   // runs twice over harmlessly
  db.exec(readFileSync(new URL("migrations/0002_sessions.sql", here), "utf8"));
  db.exec(readFileSync(new URL("migrations/0004_coop_settle.sql", here), "utf8"));   // also in schema.sql: harmless twice
  const stmt = (sql, args = []) => ({
    sql, args,
    bind: (...a) => stmt(sql, a),
    first: async () => db.prepare(sql).get(...args) ?? null,
    run: async () => { db.prepare(sql).run(...args); return { success: true }; },
    all: async () => ({ results: db.prepare(sql).all(...args) }),
  });
  return {
    db,
    prepare: sql => stmt(sql),
    batch: async list => {
      db.exec("BEGIN");
      try {
        const out = list.map(s => ({ results: db.prepare(s.sql).all(...s.args) }));
        db.exec("COMMIT");
        return out;
      } catch (e) { db.exec("ROLLBACK"); throw e; }
    },
  };
}

const env = { DB: fakeD1() };
const week = Math.floor((Math.floor(Date.now() / 1000 / 86400) + 3) / 7);

async function call(path, body, token, ip) {
  const headers = { "Content-Type": "application/json" };
  if (token) headers.Authorization = "Bearer " + token;
  if (ip) headers["CF-Connecting-IP"] = ip;
  const res = await worker.fetch(new Request("https://test" + path, { method: "POST", headers, body: typeof body === "string" ? body : JSON.stringify(body) }), env);
  return { status: res.status, body: await res.json() };
}

async function player(name) {
  const r = await call("/v1/register", { identityToken: await appleToken("coop-test-" + name), name, map: "meadow", stars: 3, flights: 10 });
  assert.equal(r.status, 200);
  return { ...r.body, id: env.DB.db.prepare("SELECT id FROM players WHERE code = ?").get(r.body.code).id };
}

const report = (p, passengers, w = week, ip) => call("/v1/coop/report", { week: w, passengers }, p.token, ip);

test("the group total is you plus your mutual friends this week, and the goal grows with who flew", async () => {
  const a = await player("Alpha"), b = await player("Bravo"), c = await player("Charlie"), d = await player("Delta");

  let r = await report(a, 1000);
  assert.equal(r.status, 200);
  assert.deepEqual(r.body, { ok: true, week, mine: 1000, total: 1000, members: 1, tiers: [2500, 10000, 30000, 80000],
    streak: 0, friendStreak: 0, streakBy: "", topName: "", topPassengers: 0,
    last: { week: week - 1, mine: 0, total: 0, members: 1, streak: 0, friendStreak: 0, final: r.body.last.final } });   // final: by the day the test runs

  assert.equal((await call("/v1/friends/add", { code: b.code }, a.token)).status, 200);
  assert.equal((await call("/v1/friends/add", { code: c.code }, a.token)).status, 200);
  r = await report(a, 1000);
  assert.equal(r.body.total, 1000, "friends who haven't reported add nothing");
  assert.equal(r.body.members, 1, "nor count towards the goal");

  await report(b, 3000);
  await report(c, 0);
  r = await report(a, 1200);
  assert.equal(r.body.mine, 1200);
  assert.equal(r.body.total, 4200);
  assert.equal(r.body.members, 2, "a friend at zero doesn't raise the goal");
  assert.deepEqual(r.body.tiers, [4500, 18000, 54000, 144000], "the same numbers as Sim.CoopTargets(2)");

  r = await report(a, 800);
  assert.equal(r.body.mine, 1200, "a lower count for the same week doesn't lower it");

  // Only mutual friends: half a friendship (as left by a failed write) counts nothing.
  await report(d, 50000);
  env.DB.db.prepare("INSERT INTO friends (player, friend, added) VALUES (?, ?, 0)").run(a.id, d.id);
  r = await report(a, 1200);
  assert.equal(r.body.total, 4200);

  // Only this week: last week's count of a friend isn't in it.
  env.DB.db.prepare("INSERT INTO coop (player, week, passengers, updated) VALUES (?, ?, 77777, 0)").run(b.id, week - 1);
  r = await report(a, 1200);
  assert.equal(r.body.total, 4200);
  r = await report(b, 1, week - 1);
  assert.equal(r.status, 200, "a device a day behind is still in last week");
  assert.equal(r.body.total, 77777, "and is answered for that week");

  // A friend removed is out of the total at once.
  await call("/v1/friends/remove", { code: b.code }, a.token);
  r = await report(a, 1200);
  assert.equal(r.body.total, 1200);
  assert.equal(r.body.members, 1);

  // Old weeks are cleared when the player reports; deleting the account clears the rest.
  env.DB.db.prepare("INSERT INTO coop (player, week, passengers, updated) VALUES (?, ?, 5, 0)").run(a.id, week - 5);
  await report(a, 1200);
  assert.equal(env.DB.db.prepare("SELECT COUNT(*) AS n FROM coop WHERE player = ? AND week < ?").get(a.id, week - 2).n, 0);
  assert.equal((await call("/v1/delete", "", a.token)).status, 200);
  assert.equal(env.DB.db.prepare("SELECT COUNT(*) AS n FROM coop WHERE player = ?").get(a.id).n, 0);
});

// The server's clock, for the tests about a week that has ended: `week` ends at weekEnd, last week ended at weekStart.
const weekStart = (week * 7 - 3) * 86400, realNow = Date.now;
const at = unix => { Date.now = () => unix * 1000; };
const prevReport = (p, passengers, streak, prev) => call("/v1/coop/report", { week, passengers, streak, prev }, p.token);

test("last week's figures come back, a friend's report after the turn of the week included", async () => {
  at(weekStart + 3600);      // Monday, an hour into the new week: last week still takes late reports
  try {
    const a = await player("Lima"), b = await player("Mike");
    assert.equal((await call("/v1/friends/add", { code: b.code }, a.token)).status, 200);
    env.DB.db.prepare("UPDATE friends SET added = ?").run(weekStart - 86400);     // friends since last week
    await call("/v1/coop/report", { week: week - 1, passengers: 2000, streak: 9 }, a.token);
    // Lima's game turned the week over here; Mike's last report of the old week arrives afterwards.
    await call("/v1/coop/report", { week: week - 1, passengers: 3000, streak: 4 }, b.token);
    const r = await call("/v1/coop/report", { week, passengers: 10, streak: 1 }, a.token);
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.last, { week: week - 1, mine: 2000, total: 5000, members: 2, streak: 9, friendStreak: 4, final: false });
    assert.equal(r.body.total, 10, "this week's own count is unchanged");
  } finally { Date.now = realNow; }
});

test("what was played offline at the end of a week is still counted when it is sent on Monday", async () => {
  at(weekStart - 3 * 86400);
  try {
    const a = await player("November"), b = await player("Oscar");
    assert.equal((await call("/v1/friends/add", { code: b.code }, a.token)).status, 200);
    await call("/v1/coop/report", { week: week - 1, passengers: 1000, streak: 2 }, a.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 500, streak: 1 }, b.token);
    // November plays Sunday with no signal: 3,700 more passengers the server never hears of. Monday, back online, the
    // game reports the new week and carries last week's count along.
    at(weekStart + 9 * 3600);
    let r = await prevReport(a, 0, 0, { week: week - 1, passengers: 4700, streak: 6 });
    assert.equal(r.status, 200);
    assert.equal(r.body.last.mine, 4700, "the server now holds all of it");
    assert.equal(r.body.last.total, 5200);
    assert.equal(r.body.last.final, false);
    r = await prevReport(b, 0, 0);
    assert.equal(r.body.last.total, 5200, "and the friend's week counts it too");
    assert.equal(r.body.last.friendStreak, 6);
    // Never lowered, and a `prev` for any other week is ignored.
    r = await prevReport(a, 5, 0, { week: week - 1, passengers: 10, streak: 0 });
    assert.equal(r.body.last.mine, 4700);
    r = await prevReport(a, 5, 0, { week: week - 2, passengers: 999999, streak: 0 });
    assert.equal(r.body.last.mine, 4700);
    assert.equal(r.body.mine, 5);
  } finally { Date.now = realNow; }
});

test("a week that has ended is counted over the friends of that week, whatever is added or removed afterwards", async () => {
  at(weekStart - 2 * 86400);
  try {
    const a = await player("Papa"), b = await player("Quebec"), c = await player("Romeo"), d = await player("Sierra");
    for (const f of [b, c]) assert.equal((await call("/v1/friends/add", { code: f.code }, a.token)).status, 200);
    await call("/v1/coop/report", { week: week - 1, passengers: 2000, streak: 3 }, a.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 3000, streak: 8 }, b.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 1000, streak: 1 }, c.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 9000, streak: 50 }, d.token);

    at(weekStart + 3600);      // Monday
    let r = await prevReport(a, 0, 0);
    assert.equal(r.body.last.total, 6000);
    assert.equal(r.body.last.members, 3);
    // Papa removes Quebec, blocks Romeo and adds Sierra: none of it was so when last week closed.
    assert.equal((await call("/v1/friends/remove", { code: b.code }, a.token)).status, 200);
    assert.equal((await call("/v1/friends/block", { code: c.code }, a.token)).status, 200);
    assert.equal((await call("/v1/friends/add", { code: d.code }, a.token)).status, 200);
    r = await prevReport(a, 0, 0);
    assert.deepEqual(r.body.last, { week: week - 1, mine: 2000, total: 6000, members: 3, streak: 3, friendStreak: 8, final: false });
    assert.equal(r.body.members, 1, "this week's group is the friends of now (Sierra has not flown yet)");
    r = await prevReport(b, 0, 0);
    assert.equal(r.body.last.total, 5000, "Quebec's last week still has Papa in it");
    r = await prevReport(d, 0, 0);
    assert.equal(r.body.last.total, 9000, "and Sierra's has not gained a friend it did not have");
    // A friendship that ended before the week closed is not part of it.
    const e = await player("Tango"), f = await player("Uniform");
    at(weekStart - 86400);
    assert.equal((await call("/v1/friends/add", { code: f.code }, e.token)).status, 200);
    await call("/v1/coop/report", { week: week - 1, passengers: 100 }, e.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 700 }, f.token);
    assert.equal((await call("/v1/friends/remove", { code: f.code }, e.token)).status, 200);
    at(weekStart + 3600);
    r = await prevReport(e, 0, 0);
    assert.equal(r.body.last.total, 100);
  } finally { Date.now = realNow; }
});

test("two days after a week ends it is final: late reports are no longer taken and the figures never move", async () => {
  at(weekStart - 2 * 86400);
  try {
    const a = await player("Victor"), b = await player("Whiskey");
    assert.equal((await call("/v1/friends/add", { code: b.code }, a.token)).status, 200);
    await call("/v1/coop/report", { week: week - 1, passengers: 2000, streak: 3 }, a.token);
    await call("/v1/coop/report", { week: week - 1, passengers: 3000, streak: 8 }, b.token);

    at(weekStart + 47 * 3600);
    let r = await prevReport(a, 1, 0, { week: week - 1, passengers: 2500, streak: 3 });
    assert.equal(r.body.last.mine, 2500, "inside the two days: taken");
    assert.equal(r.body.last.final, false);

    at(weekStart + 49 * 3600);
    r = await prevReport(a, 2, 0, { week: week - 1, passengers: 9999, streak: 99 });
    assert.deepEqual(r.body.last, { week: week - 1, mine: 2500, total: 5500, members: 2, streak: 3, friendStreak: 8, final: true });
    // Whiskey's game, a week behind on its clock, tries to raise last week directly; the friendship ends; the rows
    // of that week are even changed by hand. Victor's settled week stays as it was.
    await call("/v1/coop/report", { week: week - 1, passengers: 50000, streak: 500 }, b.token);
    assert.equal((await call("/v1/friends/remove", { code: b.code }, a.token)).status, 200);
    env.DB.db.prepare("UPDATE coop SET passengers = 1 WHERE week = ?").run(week - 1);
    r = await prevReport(a, 3, 0);
    assert.deepEqual(r.body.last, { week: week - 1, mine: 2500, total: 5500, members: 2, streak: 3, friendStreak: 8, final: true });
    // Deleting the account takes the settled week and the ended friendships with it.
    assert.equal((await call("/v1/delete", "", a.token)).status, 200);
    assert.equal(env.DB.db.prepare("SELECT COUNT(*) AS n FROM coop_final WHERE player = ?").get(a.id).n, 0);
    assert.equal(env.DB.db.prepare("SELECT COUNT(*) AS n FROM former WHERE player = ?1 OR friend = ?1").get(a.id).n, 0);
  } finally { Date.now = realNow; }
});

test("the reply names who helped: the friend with the longest streak and the one who carried the most", async () => {
  const a = await player("Foxtrot"), b = await player("Golf"), c = await player("Hotel"), d = await player("India");
  const send = (p, passengers, streak) => call("/v1/coop/report", { week, passengers, streak }, p.token);
  for (const f of [b, c]) assert.equal((await call("/v1/friends/add", { code: f.code }, a.token)).status, 200);

  let r = await send(a, 500, 12);
  assert.equal(r.body.streak, 12);
  assert.equal(r.body.friendStreak, 0); assert.equal(r.body.streakBy, ""); assert.equal(r.body.topName, "");

  await send(b, 9000, 4);
  await send(c, 200, 31);
  r = await send(a, 600, 9);
  assert.equal(r.body.streak, 12, "a shorter streak for the same week doesn't lower it");
  assert.equal(r.body.friendStreak, 31); assert.equal(r.body.streakBy, "Hotel");
  assert.equal(r.body.topName, "Golf"); assert.equal(r.body.topPassengers, 9000);

  // A stranger's week is nobody's business; an old client that sends no streak leaves it alone.
  await send(d, 99999, 500);
  r = await call("/v1/coop/report", { week, passengers: 700 }, a.token);
  assert.equal(r.body.streak, 12);
  assert.equal(r.body.friendStreak, 31); assert.equal(r.body.topName, "Golf");
  r = await send(a, 700, 1e12);
  assert.equal(r.body.streak, 1_000_000, "capped");

  // A friend removed is no longer named.
  await call("/v1/friends/remove", { code: c.code }, a.token);
  r = await send(a, 700, 0);
  assert.equal(r.body.friendStreak, 4); assert.equal(r.body.streakBy, "Golf");
});

test("a report is checked like every other call", async () => {
  const e = await player("Echo");
  assert.equal((await call("/v1/coop/report", { week, passengers: 5 })).status, 401, "no token");
  assert.equal((await call("/v1/coop/report", { week, passengers: 5 }, "0".repeat(64))).status, 401, "a token nobody holds");
  assert.equal((await report(e, 5, week + 2)).status, 422, "a clock far out");
  assert.equal((await report(e, 5, week - 2)).status, 422);
  assert.equal((await report(e, 5, "12")).status, 422, "the week is a whole number");
  assert.equal((await report(e, 5, 2.5)).status, 422);
  assert.equal((await call("/v1/coop/report", "{week:", e.token)).status, 400);
  assert.equal((await call("/v1/coop/report", JSON.stringify({ week, passengers: 1, pad: "x".repeat(5000) }), e.token)).status, 413);

  let r = await report(e, -40);
  assert.equal(r.body.mine, 0, "never below zero");
  r = await report(e, 1e15);
  assert.equal(r.body.mine, 2_000_000_000, "nor above the cap");
  r = await report(e, "lots");
  assert.equal(r.body.mine, 2_000_000_000, "junk counts as nothing, and the best stays");

  const got = [];
  for (let i = 0; i < 31; i++) got.push((await report(e, 1, week, "203.0.113.9")).status);
  assert.deepEqual(got.slice(0, 30), Array(30).fill(200));
  assert.equal(got[30], 429, "30 reports in ten minutes from one address, then a pause");
});

test("a shared challenge shift has a page anyone can open, and only the three that exist", async () => {
  for (const id of ["bowser", "whiteout", "stands"]) {
    const res = await worker.fetch(new Request("https://test/shift/" + id), env);
    assert.equal(res.status, 200);
    assert.match(res.headers.get("Content-Type"), /text\/html/);
    const html = await res.text();
    assert.ok(html.includes("crosswind://shift/" + id), "it opens the game on that shift");
    assert.ok(html.includes("apps.apple.com") && html.includes("play.google.com"));
    assert.equal(res.headers.get("Set-Cookie"), null);
  }
  for (const id of ["nothing", "constructor", "__proto__", "bowser/x", "<script>"])
    assert.equal((await worker.fetch(new Request("https://test/shift/" + encodeURIComponent(id)), env)).status, 404, id);
});
