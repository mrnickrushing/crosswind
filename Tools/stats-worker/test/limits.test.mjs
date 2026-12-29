// The day's share of events and the limit per address. Run with `node --test` in Tools/stats-worker (Node 22+).
import { test } from "node:test";
import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { readFileSync } from "node:fs";
import worker from "../worker.js";

const db = new DatabaseSync(":memory:");
db.exec(readFileSync(new URL("../schema.sql", import.meta.url), "utf8"));
const statement = (sql, args = []) => ({
  bind: (...a) => statement(sql, a),
  run: async () => db.prepare(sql).run(...args),
  first: async () => db.prepare(sql).get(...args) ?? null,
});
const DB = { prepare: sql => statement(sql), batch: async list => Promise.all(list.map(s => s.run())) };
const event = { type: "Test.event", clientUser: "a".repeat(64), payload: {} };
const send = (env = { DB }, n = 1) => worker.fetch(new Request("https://w/v1/events", { method: "POST", headers: { "cf-connecting-ip": "203.0.113.7" },
  body: JSON.stringify(Array(n).fill(event)) }), env);
const count = () => db.prepare("SELECT COUNT(*) AS n FROM events").get().n;

test("events are filed up to the day's share and refused after it, until tomorrow", async () => {
  for (let i = 0; i < 60; i++) assert.equal((await send({ DB }, 50)).status, 200);
  assert.equal(count(), 3000);
  assert.equal((await send()).status, 429);
  assert.equal(count(), 3000);
  db.exec("UPDATE events SET received = '2020-01-01T00:00:00.000Z'");
  assert.equal((await send()).status, 200);
});

test("an address over its limit is turned away before anything is stored", async () => {
  const keys = [], before = count();
  const env = { DB, GATE: { limit: async ({ key }) => { keys.push(key); return { success: false }; } } };
  assert.equal((await send(env)).status, 429);
  assert.deepEqual(keys, ["203.0.113.7"]);
  assert.equal(count(), before);
  assert.equal((await worker.fetch(new Request("https://w/v1/health"), env)).status, 200);
});
