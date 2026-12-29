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

test("events are filed up to the day's share; the rest is dropped with a 200, until tomorrow", async () => {
  for (let i = 0; i < 59; i++) await send({ DB }, 50);
  await send({ DB }, 49);
  assert.equal(count(), 2999);
  const all = await Promise.all(Array.from({ length: 5 }, () => send({ DB }, 50)));
  assert.deepEqual(all.map(r => r.status), Array(5).fill(200));   // a refusal would be resent at once, over and over
  assert.equal(count(), 3000);
  db.exec("UPDATE events SET received = '2020-01-01T00:00:00.000Z'");
  await send();
  assert.equal(count(), 3001);
});

test("an address over its limit gets nothing stored", async () => {
  const keys = [], before = count();
  const env = { DB, GATE: { limit: async ({ key }) => { keys.push(key); return { success: false }; } } };
  const res = await send(env);
  assert.equal(res.status, 200);
  assert.equal(await res.text(), "0");
  assert.deepEqual(keys, ["203.0.113.7"]);
  assert.equal(count(), before);
  assert.equal((await worker.fetch(new Request("https://w/v1/health"), env)).status, 200);
});
