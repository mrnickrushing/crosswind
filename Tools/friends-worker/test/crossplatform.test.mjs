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

const b64url = buf => Buffer.from(buf).toString("base64url");
async function claim(handoff) {
  const res = await worker.fetch(new Request("https://test/v1/apple/claim", { method: "POST",
    headers: { "Content-Type": "application/json", "CF-Connecting-IP": "10.8.0." + (++ip % 250) }, body: JSON.stringify({ handoff }) }), env);
  return { status: res.status, body: await res.json() };
}
const linkOf = async res => new URL(/url=([^"]+)"/.exec(await res.text())[1].replace(/&amp;/g, "&").replace("crosswind://", "https://x/"));

test("Apple's web answer is claimed once, only with the secret behind the state; the link carries nothing else", async () => {
  const handoff = b64url(crypto.getRandomValues(new Uint8Array(32)));
  const state = b64url(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(handoff))));
  const nonce = b64url(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode("nonce:" + handoff))));
  const idToken = await appleToken("000888.web.person", { aud: "com.rushingtech.crosswind.signin", nonce });

  // A token from another attempt, sent under this state first, claims nothing and spoils nothing the attacker can use.
  const handoff2 = b64url(crypto.getRandomValues(new Uint8Array(32)));
  const state2 = b64url(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(handoff2))));
  await returned({ state: state2, id_token: await appleToken("000999.attacker", { aud: "com.rushingtech.crosswind.signin", nonce: state2 }) });
  assert.equal((await claim(handoff2)).status, 404, "a token whose nonce isn't the secret's is refused at the claim");
  const res = await returned({ state, code: "c0de", id_token: idToken, user: JSON.stringify({ name: { firstName: "Ada" } }) });
  assert.equal(res.status, 200);
  assert.equal(res.headers.get("Cache-Control"), "no-store");
  const link = await linkOf(res);
  assert.equal(link.pathname, "/signin/apple");
  assert.deepEqual([...link.searchParams.keys()], ["state"], "no token or code in the link");
  assert.equal(link.searchParams.get("state"), state);

  assert.equal((await claim(b64url(crypto.getRandomValues(new Uint8Array(32))))).status, 404, "another secret claims nothing");
  assert.equal((await claim(state)).status, 404, "the state itself (all a link thief has) claims nothing");
  const got = await claim(handoff);
  assert.equal(got.status, 200); assert.equal(got.body.identityToken, idToken); assert.equal(got.body.name, "Ada");
  assert.equal((await claim(handoff)).status, 404, "once only");
  assert.equal((await register("apple", got.body.identityToken)).status, 200);
});

test("Apple's web page refuses tokens for the iPhone app, a cancel goes back as a cancel, odd states are dropped", async () => {
  const state = b64url(crypto.getRandomValues(new Uint8Array(32)));
  const wrong = await linkOf(await returned({ state, id_token: await appleToken("000888.web.person") }));
  assert.equal(wrong.searchParams.get("error"), "failed", "a token for the app itself is not what this page takes");
  assert.equal((await linkOf(await returned({ state, error: "user_cancelled_authorize" }))).searchParams.get("error"), "cancelled");
  const odd = await returned({ state: "<script>", id_token: "a.b.c" });
  assert.ok(!(await odd.clone().text()).includes("<script>"));
  assert.equal((await linkOf(odd)).searchParams.get("state"), "");
  assert.equal((await worker.fetch(new Request("https://test/apple/return"), env)).status, 405);
});
