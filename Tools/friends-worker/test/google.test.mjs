// Sign in with Google (Android) and the picture a player chooses. Run: node --test   (in Tools/friends-worker)
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../worker.js";
import { appleToken, googleToken, strangerKey, GOOGLE_CLIENT } from "./apple.mjs";

const here = new URL("..", import.meta.url);

function fakeD1() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("schema.sql", here), "utf8"));
  db.exec(readFileSync(new URL("migrations/0002_sessions.sql", here), "utf8"));
  const stmt = (sql, args = []) => ({
    sql, args,
    bind: (...a) => stmt(sql, a),
    first: async () => db.prepare(sql).get(...args) ?? null,
    run: async () => { db.prepare(sql).run(...args); return { success: true }; },
    all: async () => ({ results: db.prepare(sql).all(...args) }),
  });
  return {
    db, prepare: sql => stmt(sql),
    batch: async list => {
      db.exec("BEGIN");
      try { const out = list.map(s => ({ results: db.prepare(s.sql).all(...s.args) })); db.exec("COMMIT"); return out; }
      catch (e) { db.exec("ROLLBACK"); throw e; }
    },
  };
}

const db = fakeD1();
const env = { DB: db, GOOGLE_CLIENT_ID: GOOGLE_CLIENT }, unset = { DB: db };
let ip = 0;
async function call(path, body, token, method = "POST", e = env) {
  const headers = { "Content-Type": "application/json", "CF-Connecting-IP": "10.1.0." + (++ip % 250) };
  if (token) headers.Authorization = "Bearer " + token;
  const res = await worker.fetch(new Request("https://test" + path, { method, headers, body: method === "GET" ? undefined : JSON.stringify(body ?? {}) }), e);
  return { status: res.status, body: await res.json() };
}
const google = async (identityToken, extra = {}, e = env) =>
  call("/v1/register", { provider: "google", identityToken, name: "Droid", map: "meadow", stars: 1, flights: 0, ...extra }, null, "POST", e);

test("an account opens with a genuine Google token for this game's client id, and with nothing less", async () => {
  const sub = "108204268033311374519";
  assert.equal((await google(await googleToken(sub), {}, unset)).status, 401, "no client id configured: Google sign-in is off");
  assert.equal((await google(await googleToken(sub, {}, strangerKey))).status, 401, "signed by a key Google never published");
  assert.equal((await google(await googleToken(sub, { aud: "999-other.apps.googleusercontent.com" }))).status, 401, "issued for another app");
  assert.equal((await google(await googleToken(sub, { iss: "https://evil.example" }))).status, 401, "from another issuer");
  assert.equal((await google(await googleToken(sub, { exp: Math.floor(Date.now() / 1000) - 7200 }))).status, 401, "expired");
  assert.equal((await google(await appleToken("000123.abcdef.4567"))).status, 401, "an Apple token is not a Google one");
  assert.equal((await call("/v1/register", { identityToken: await googleToken(sub), name: "x" })).status, 401, "nor a Google token an Apple one");
  const ok = await google(await googleToken(sub));
  assert.equal(ok.status, 200);
  assert.match(ok.body.token, /^[0-9a-f]{64}$/);
  const again = await google(await googleToken(sub, { iss: "accounts.google.com" }));
  assert.equal(again.body.code, ok.body.code, "the same Google account, by either spelling of the issuer");
});

test("the same id from Apple and from Google is two accounts", async () => {
  const sub = "200000000000000000001";
  const g = await google(await googleToken(sub));
  const a = await call("/v1/register", { identityToken: await appleToken(sub), name: "Pilot", map: "meadow", stars: 1, flights: 0 });
  assert.equal(a.status, 200);
  assert.notEqual(a.body.code, g.body.code);
});

test("a friend sees the picture a player chose, and only one of the game's own", async () => {
  const me = await google(await googleToken("300000000000000000001"), { icon: 7 });
  const pal = await call("/v1/register", { identityToken: await appleToken("003333.icon.test"), name: "Pal", map: "meadow", stars: 2, flights: 5, icon: 99 });
  const added = await call("/v1/friends/add", { code: me.body.code }, pal.body.token);
  assert.equal(added.status, 200);
  assert.equal(added.body.friend.icon, 7);
  const mine = await call("/v1/friends", null, me.body.token, "GET");
  assert.equal(mine.body.friends[0].icon, 0, "a number outside the set is the first picture");
  assert.equal((await call("/v1/profile", { name: "Pal", map: "meadow", stars: 2, flights: 5, icon: 15 }, pal.body.token)).status, 200);
  assert.equal((await call("/v1/friends", null, me.body.token, "GET")).body.friends[0].icon, 15);
  assert.equal((await call("/v1/profile", { name: "Pal", map: "meadow", stars: 2, flights: 5 }, pal.body.token)).status, 200);
  assert.equal((await call("/v1/friends", null, me.body.token, "GET")).body.friends[0].icon, 15, "an older game that sends no picture leaves it alone");
  await call("/v1/register", { identityToken: await appleToken("003333.icon.test"), name: "Pal", map: "meadow", stars: 2, flights: 5 });
  assert.equal((await call("/v1/friends", null, me.body.token, "GET")).body.friends[0].icon, 15, "and so does signing in again from one");
  assert.equal((await call("/v1/profile", { name: "Pal", map: "meadow", stars: 2, flights: 5, icon: "7" }, pal.body.token)).status, 200);
  assert.equal((await call("/v1/friends", null, me.body.token, "GET")).body.friends[0].icon, 0, "a picture must be a whole number");
});

test("deleting a Google account erases it without asking Apple anything", async () => {
  const me = await google(await googleToken("400000000000000000001"));
  const gone = await call("/v1/delete", {}, me.body.token);
  assert.equal(gone.status, 200);
  assert.equal(gone.body.appleRevoked, false);
  assert.equal((await call("/v1/friends", null, me.body.token, "GET")).status, 401);
});
