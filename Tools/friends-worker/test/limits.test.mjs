// The limit per address, and the two times that are written now and then instead of on every request.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../worker.js";
import { appleToken } from "./apple.mjs";

const db = new DatabaseSync(":memory:");
db.exec(readFileSync(new URL("../schema.sql", import.meta.url), "utf8"));
const stmt = (sql, args = []) => ({
  bind: (...a) => stmt(sql, a),
  first: async () => db.prepare(sql).get(...args) ?? null,
  run: async () => db.prepare(sql).run(...args),
  all: async () => ({ results: db.prepare(sql).all(...args) }),
});
const DB = { prepare: sql => stmt(sql), batch: async list => Promise.all(list.map(s => s.all())) };
const get = (env, token) => worker.fetch(new Request("https://test/v1/friends", { headers: { Authorization: "Bearer " + token, "CF-Connecting-IP": "203.0.113.7" } }), env);

test("limits per address, and few writes for a friends list opened often", async () => {
  const made = await worker.fetch(new Request("https://test/v1/register", { method: "POST", body: JSON.stringify({ identityToken: await appleToken("limits-test"), name: "Alpha" }) }), { DB });
  const { token } = await made.json();
  const t = Math.floor(Date.now() / 1000);

  db.prepare("UPDATE players SET last_seen = ?").run(t - 100);
  db.prepare("UPDATE sessions SET last_used = ?").run(t - 100);
  assert.equal((await get({ DB }, token)).status, 200);
  assert.equal(db.prepare("SELECT last_seen AS n FROM players").get().n, t - 100);
  assert.equal(db.prepare("SELECT last_used AS n FROM sessions").get().n, t - 100);

  db.prepare("UPDATE players SET last_seen = ?").run(t - 400);
  db.prepare("UPDATE sessions SET last_used = ?").run(t - 90000);
  assert.equal((await get({ DB }, token)).status, 200);
  assert.ok(db.prepare("SELECT last_seen AS n FROM players").get().n >= t);
  assert.ok(db.prepare("SELECT last_used AS n FROM sessions").get().n >= t);

  const keys = [];
  const env = { DB, GATE: { limit: async ({ key }) => { keys.push(key); return { success: false }; } } };
  assert.equal((await get(env, token)).status, 429);
  assert.deepEqual(keys, ["203.0.113.7"]);
});
