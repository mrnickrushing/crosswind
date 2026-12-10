// Signing in: only a genuine Apple identity token for this app opens an account, and each device has its own session.
// Run: node --test   (in Tools/friends-worker)
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../worker.js";
import { appleToken, strangerKey } from "./apple.mjs";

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

const env = { DB: fakeD1() };
let ip = 0;
async function call(path, body, token, method = "POST") {
  const headers = { "Content-Type": "application/json", "CF-Connecting-IP": "10.0.0." + (++ip % 250) };
  if (token) headers.Authorization = "Bearer " + token;
  const res = await worker.fetch(new Request("https://test" + path, { method, headers, body: method === "GET" ? undefined : JSON.stringify(body ?? {}) }), env);
  return { status: res.status, body: await res.json() };
}
const register = async (identityToken, name = "Pilot") => call("/v1/register", { identityToken, name, map: "meadow", stars: 1, flights: 0 });

test("an account opens only with a genuine, current Apple token for this app", async () => {
  assert.equal((await call("/v1/register", { account: "000123.abcdef.4567" })).status, 426, "an account id alone is not proof");
  assert.equal((await register("not.a.jwt")).status, 401);
  assert.equal((await register(await appleToken("000123.abcdef.4567", {}, strangerKey))).status, 401, "signed by a key Apple never published");
  assert.equal((await register(await appleToken("000123.abcdef.4567", { aud: "com.someone.else" }))).status, 401, "issued for another app");
  assert.equal((await register(await appleToken("000123.abcdef.4567", { iss: "https://evil.example" }))).status, 401, "from another issuer");
  assert.equal((await register(await appleToken("000123.abcdef.4567", { exp: Math.floor(Date.now() / 1000) - 3600 }))).status, 401, "expired");
  const ok = await register(await appleToken("000123.abcdef.4567"));
  assert.equal(ok.status, 200);
  assert.match(ok.body.token, /^[0-9a-f]{64}$/);
  assert.equal(ok.body.code.length, 6);
});

test("each device keeps its own session, and signing out ends only that one", async () => {
  const a = await register(await appleToken("001111.device.test"), "Phone");
  const b = await register(await appleToken("001111.device.test"), "Tablet");
  assert.equal(a.body.code, b.body.code, "the same account");
  assert.notEqual(a.body.token, b.body.token);
  assert.equal((await call("/v1/friends", null, a.body.token, "GET")).status, 200, "the phone stays signed in when the tablet signs in");
  assert.equal((await call("/v1/friends", null, b.body.token, "GET")).status, 200);

  assert.equal((await call("/v1/signout", {}, a.body.token)).status, 200);
  assert.equal((await call("/v1/friends", null, a.body.token, "GET")).status, 401, "the phone's session is gone");
  assert.equal((await call("/v1/friends", null, b.body.token, "GET")).status, 200, "the tablet's is not");

  assert.equal((await call("/v1/delete", {}, b.body.token)).status, 200);
  assert.equal((await call("/v1/friends", null, b.body.token, "GET")).status, 401, "deleting the account ends every session");
  assert.equal(env.DB.db.prepare("SELECT COUNT(*) AS n FROM sessions").get().n, 1, "only the other test's account is left");
});

test("a player signed in before sessions existed stays signed in", async () => {
  const d = fakeD1();
  d.db.exec("DROP TABLE sessions");
  d.db.prepare("INSERT INTO players (account, token, code, name, map, stars, flights, created, last_seen) VALUES ('h', ?, 'ABCDEF', 'Old', 'meadow', 2, 9, 1, 1)")
    .run(await sha256hex("ab".repeat(32)));
  d.db.exec(readFileSync(new URL("migrations/0002_sessions.sql", here), "utf8"));
  const res = await worker.fetch(new Request("https://test/v1/friends", { headers: { Authorization: "Bearer " + "ab".repeat(32) } }), { DB: d });
  assert.equal(res.status, 200);
});

async function sha256hex(s) {
  const h = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  return [...new Uint8Array(h)].map(b => b.toString(16).padStart(2, "0")).join("");
}
