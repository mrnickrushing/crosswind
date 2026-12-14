// Both sign-ins on both platforms: Apple through its web page on Android (the Services ID), Google through the iOS
// client on iPhone. Run: node --test   (in Tools/friends-worker)
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../worker.js";
import { appleToken, googleToken } from "./apple.mjs";

const here = new URL("..", import.meta.url);
const IOS_CLIENT = "1234-ios.apps.googleusercontent.com", WEB_CLIENT = "1234-web.apps.googleusercontent.com";

function fakeD1() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("schema.sql", here), "utf8"));
  db.exec(readFileSync(new URL("migrations/0002_sessions.sql", here), "utf8"));
  const stmt = (sql, args = []) => ({
    sql, args, bind: (...a) => stmt(sql, a),
    first: async () => db.prepare(sql).get(...args) ?? null,
    run: async () => { db.prepare(sql).run(...args); return { success: true }; },
    all: async () => ({ results: db.prepare(sql).all(...args) }),
  });
  return { prepare: sql => stmt(sql), batch: async list => list.map(s => ({ results: db.prepare(s.sql).all(...s.args) })) };
}
const env = { DB: fakeD1(), GOOGLE_CLIENT_ID: WEB_CLIENT + "," + IOS_CLIENT };
let ip = 0;
async function register(provider, identityToken) {
  const res = await worker.fetch(new Request("https://test/v1/register", { method: "POST",
    headers: { "Content-Type": "application/json", "CF-Connecting-IP": "10.9.0." + (++ip % 250) },
    body: JSON.stringify({ provider, identityToken, name: "Pilot", map: "meadow", stars: 1, flights: 0 }) }), env);
  return { status: res.status, body: await res.json() };
}
const returned = form => worker.fetch(new Request("https://test/apple/return", { method: "POST",
  headers: { "Content-Type": "application/x-www-form-urlencoded" }, body: new URLSearchParams(form).toString() }), env);

test("an Apple token from Android's web sign-in is the same account as on iPhone", async () => {
  const phone = await register("apple", await appleToken("000777.same.person"));
  const web = await register("apple", await appleToken("000777.same.person", { aud: "com.rushingtech.crosswind.signin" }));
  assert.equal(phone.status, 200); assert.equal(web.status, 200);
  assert.equal(web.body.code, phone.body.code, "one account, one friend code");
  assert.equal((await register("apple", await appleToken("000777.same.person", { aud: "com.rushingtech.other.signin" }))).status, 401);
});

test("a Google token from the iPhone client signs in, and is the same account as on Android", async () => {
  const android = await register("google", await googleToken("g-555-person", { aud: WEB_CLIENT }));
  const iphone = await register("google", await googleToken("g-555-person", { aud: IOS_CLIENT }));
  assert.equal(iphone.status, 200);
  assert.equal(iphone.body.code, android.body.code);
  assert.equal((await register("google", await googleToken("g-555-person", { aud: "999-stranger.apps.googleusercontent.com" }))).status, 401);
});

test("Apple's web answer goes straight back to the game, and nothing else rides along", async () => {
  const res = await returned({ state: "abcdefghijklmnop1234", code: "c0de", id_token: "a.b.c", user: JSON.stringify({ name: { firstName: "Ada" } }) });
  assert.equal(res.status, 200);
  const page = await res.text();
  const link = /url=([^"]+)"/.exec(page)[1].replace(/&amp;/g, "&");
  assert.ok(link.startsWith("crosswind://signin/apple?"));
  const q = new URL(link.replace("crosswind://", "https://x/")).searchParams;
  assert.equal(q.get("state"), "abcdefghijklmnop1234"); assert.equal(q.get("id_token"), "a.b.c"); assert.equal(q.get("code"), "c0de"); assert.equal(q.get("name"), "Ada");
  assert.equal(res.headers.get("Cache-Control"), "no-store");

  const cancel = /url=([^"]+)"/.exec(await (await returned({ state: "abcdefghijklmnop1234", error: "user_cancelled_authorize" })).text())[1].replace(/&amp;/g, "&");
  assert.equal(new URL(cancel.replace("crosswind://", "https://x/")).searchParams.get("error"), "cancelled");
  const odd = /url=([^"]+)"/.exec(await (await returned({ state: "<script>", id_token: "a.b.c" })).text())[1];
  assert.ok(!odd.includes("<"), "a strange state is dropped, never echoed");
  assert.equal((await worker.fetch(new Request("https://test/apple/return"), env)).status, 405);
});
