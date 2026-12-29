// Crosswind friends: sign in with Apple (iPhone, iPad) or with Google (Android), get a short friend code, add friends by code and see their airports
// (Game/Platform/FriendsClient.cs; rules shared with Core/Friends.cs). Stored in D1 (schema.sql). Registering needs an
// identity token from Apple or Google, checked here against their published keys (issuer, audience = this app, expiry):
// the account is the token's subject, never an id the caller names. Each device gets its own session token
// (sessions), revoked by signing out there or by deleting the account. The account id and the session tokens are kept
// only as SHA-256 hashes; no IPs, emails or other request details are stored or
// logged. The only free text is the display name, cleaned and screened by cleanName; players can block and report
// one another (blocks, reports). The co-op week (coop): each player's passengers this week, summed over them and their
// mutual friends (Core/Sim.Coop.cs claims the tiers). See README.md.

const APPLE_ISSUER = "https://appleid.apple.com", APPLE_KEYS = "https://appleid.apple.com/auth/keys";
// The audiences an Apple identity token may be for: the app itself (iPhone, iPad), and the Services ID Android's Sign in
// with Apple uses through the web (grouped under the app in the developer account, so a player is the same account on
// both). APP_IDS[0] stays the app: it is the client the iPhone's authorization codes belong to.
const APP_IDS = ["com.rushingtech.crosswind", "com.rushingtech.crosswind.signin"];
const APPLE_WEB_CLIENT = APP_IDS[1];
// Sign in with Google: the ID token's audience is the OAuth client the game signed in through (the web client on
// Android, the iOS client on iPhone and iPad), given to the worker as the variable GOOGLE_CLIENT_ID (several separated by
// commas). Until it is set, Google sign-ins are refused.
const GOOGLE_ISSUERS = ["https://accounts.google.com", "accounts.google.com"], GOOGLE_KEYS = "https://www.googleapis.com/oauth2/v3/certs";
const ICONS = 16;                                 // the pictures a player can choose from (FriendRules.Faces)
const MAX_SESSIONS = 10;                          // devices signed in at once; the oldest goes when an eleventh signs in
const MAX_BODY = 4 * 1024, MAX_FRIENDS = 50, NAME_MAX = 20, MAP_MAX = 24;
const MAX_STARS = 99, MAX_FLIGHTS = 2_000_000_000, MAX_PASSENGERS = 2_000_000_000, MAX_STREAK = 1_000_000;
// The co-op week's tiers for one player; each other member adds four fifths. Keep in step with Sim.CoopBase and
// Sim.CoopTarget (Core/Sim.Coop.cs): the game claims by its own copy, these are reported for anyone reading the reply.
const COOP_BASE = [2500, 10000, 30000, 80000], COOP_MAX_MEMBERS = MAX_FRIENDS + 1;
// A week that has ended still takes reports for two days (a Sunday played offline, sent on Monday), then it is final.
// Ended friendships are kept three weeks, long enough for any week they were part of to be settled.
const COOP_LATE = 48 * 3600, FORMER_KEPT = 21 * 86400;
const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // no 0/O/1/I; 32 symbols, so a byte maps onto it evenly
const CODE_LEN = 6;
const DEFAULT_NAME = "Airport Manager";
const OK_CHAR = /^[\p{L}\p{Nd} '\-._]$/u;

// Names others can see are screened (App Review guideline 1.2). Keep in step with FriendRules (Core/Friends.cs):
// a name is folded (lower case, common digit/symbol swaps undone, everything but letters dropped) and refused when
// it holds one of ROOTS anywhere or one of WORDS as a whole word; a refused name becomes "Airport Manager".
const ROOTS = ["fuck", "fuk", "shit", "cunt", "nigg", "niga", "faggot", "bitch", "whore", "slut", "rapist", "nazi",
  "hitler", "porn", "penis", "vagina", "retard", "wank", "twat", "kike", "chink", "dildo", "pussy", "bastard", "asshole",
  "jizz", "boner", "blowjob", "handjob", "kkk"];
const WORDS = ["ass", "arse", "dicks", "cock", "cocks", "fag", "fags", "spic", "tit", "tits", "cum", "sex", "rape",
  "raped", "nude", "nudes", "anal", "piss", "coon", "gook", "homo", "dyke", "tranny"];
const SWAPS = { "0": "o", "1": "i", "3": "e", "4": "a", "5": "s", "7": "t", "8": "b", "@": "a", "$": "s", "!": "i" };

// Per-IP limits, per isolate, in memory only: the key is a hash of the address salted with a value that dies with
// the isolate, so nothing about an address is ever written anywhere.
const LIMITS = { register: [10, 600], add: [30, 600], coop: [30, 600] };   // [requests, seconds]
let salt = null;   // drawn at the first request (no random values at global scope)
let lastRetry = 0;   // when retryRevocations last ran in this isolate
const hits = new Map();

export default {
  async fetch(req, env, ctx) {
    try {
      // Failed Sign in with Apple revocations are retried in the background of a sign-in, at most hourly per isolate
      // (no cron: the account's free plan has no cron triggers left).
      if (ctx && new URL(req.url).pathname === "/v1/register" && Date.now() - lastRetry > 3600_000) {
        lastRetry = Date.now();
        ctx.waitUntil(retryRevocations(env).catch(() => {}));
      }
      return await route(req, env);
    } catch {
      return fail(500, "Something went wrong");   // the error is not logged: it could carry request details
    }
  },
};

async function route(req, env) {
  const path = new URL(req.url).pathname;
  if (path === "/v1/health") return new Response("ok");
  // Every route from one address (GATE in wrangler.toml), shared by a data centre's copies of this worker; LIMITS above are
  // each copy's own. The address is only counted inside Cloudflare's limiter for that minute.
  if (env.GATE && !(await env.GATE.limit({ key: req.headers.get("CF-Connecting-IP") || "" })).success) return fail(429, "Too many tries, wait a minute");
  if (path.startsWith("/shift/")) return shiftPage(path.slice(7), new URL(req.url).searchParams.get("s"));
  if (path === "/apple/return") return appleReturn(req, env);

  if (path === "/v1/friends") {
    if (req.method !== "GET") return fail(405, "GET only");
    const me = await auth(req, env);
    if (!me) return fail(401, "Sign in again");
    return listFriends(env, me);
  }

  const handler = { "/v1/register": register, "/v1/signout": signout, "/v1/profile": profile, "/v1/friends/add": add,
    "/v1/friends/remove": remove, "/v1/friends/block": block, "/v1/friends/report": report, "/v1/coop/report": coopReport, "/v1/delete": del, "/v1/apple/claim": appleClaim }[path];
  if (!handler) return fail(404, "Not found");
  if (req.method !== "POST") return fail(405, "POST only");

  const text = await req.text();
  if (text.length > MAX_BODY) return fail(413, "Too large");
  let body = {};
  if (text.trim() !== "") {
    try { body = JSON.parse(text); } catch { return fail(400, "Bad JSON"); }
    if (!body || typeof body !== "object" || Array.isArray(body)) return fail(400, "Bad JSON");
  }

  if (handler === register) return register(req, env, body);
  if (handler === appleClaim) return appleClaim(req, env, body);
  const me = await auth(req, env);
  if (!me) return fail(401, "Sign in again");
  return handler(req, env, body, me);
}

async function register(req, env, body) {
  if (await limited(req, "register")) return fail(429, "Too many tries, wait a few minutes");
  // The account is whoever Apple or Google says signed in. A game too old to send a token is asked to update.
  if (typeof body.identityToken !== "string") return fail(426, "Update Crosswind to sign in to Friends");
  const google = body.provider === "google";
  const account = google ? await googleSubject(env, body.identityToken) : await appleSubject(body.identityToken);
  if (!account) return fail(401, google ? "Sign in with Google again" : "Sign in with Apple again");
  // The Apple user id is hashed as it always was; a Google one under its own prefix, so the two can never collide.
  const accountHash = await sha256((google ? "account:google:" : "account:") + account);
  const token = randomHex(32), tokenHash = await sha256(token);
  const p = cleanProfile(body), t = now();

  for (let tries = 0; tries < 8; tries++) {
    try {
      // An account that exists keeps its code; this device gets a session of its own and every other device keeps its.
      // (players.token is the first session's hash, kept only because the column is NOT NULL UNIQUE.)
      const row = await env.DB.prepare(
        "INSERT INTO players (account, token, code, name, map, stars, flights, icon, created, last_seen) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, COALESCE(?8, 0), ?9, ?10) " +
        "ON CONFLICT(account) DO UPDATE SET name = excluded.name, map = excluded.map, " +
        "stars = excluded.stars, flights = excluded.flights, icon = COALESCE(?8, players.icon), last_seen = excluded.last_seen RETURNING id, code")
        .bind(accountHash, tokenHash, newCode(), p.name, p.map, p.stars, p.flights, p.icon, t, t).first();
      await env.DB.batch([
        env.DB.prepare("INSERT INTO sessions (token, player, created, last_used) VALUES (?, ?, ?, ?)").bind(tokenHash, row.id, t, t),
        env.DB.prepare("DELETE FROM sessions WHERE player = ?1 AND token NOT IN (SELECT token FROM sessions WHERE player = ?1 ORDER BY created DESC, rowid DESC LIMIT ?2)")
          .bind(row.id, MAX_SESSIONS),
      ]);
      return json({ code: row.code, token });
    } catch (e) {
      if (!String(e && e.message).includes("UNIQUE")) throw e;   // the new code was taken: draw another
    }
  }
  return fail(503, "Try again");
}

// Ends this device's session only (signing out here); other devices stay signed in.
async function signout(req, env) {
  const m = /^Bearer ([0-9a-f]{64})$/.exec(req.headers.get("Authorization") || "");
  if (m) await env.DB.prepare("DELETE FROM sessions WHERE token = ?").bind(await sha256(m[1])).run();
  return json({ ok: true });
}

// ---- Signing in: the identity token (a JWT signed RS256 by one of the provider's published keys) ----

const keySets = new Map();   // keys URL -> { keys: Map(kid -> jwk), at }

async function signingKey(url, kid, again) {
  let set = keySets.get(url);
  if (!set || again || Date.now() - set.at > 3600_000) {
    const res = await fetch(url);
    if (!res.ok) return null;
    const body = await res.json();
    set = { keys: new Map((body.keys || []).map(k => [k.kid, k])), at: Date.now() };
    keySets.set(url, set);
  }
  return set.keys.get(kid) || null;
}

function b64url(s) {
  const bin = atob(s.replace(/-/g, "+").replace(/_/g, "/"));
  return Uint8Array.from(bin, c => c.charCodeAt(0));
}

// The user id (the token's subject) when the token is genuine, unexpired, from one of these issuers and issued for
// one of these audiences; else null.
async function tokenSubject(jwt, keysUrl, issuers, audiences) {
  if (typeof jwt !== "string" || jwt.length > 3000 || audiences.length === 0) return null;
  const parts = jwt.split(".");
  if (parts.length !== 3) return null;
  let head, claims;
  try { head = JSON.parse(new TextDecoder().decode(b64url(parts[0]))); claims = JSON.parse(new TextDecoder().decode(b64url(parts[1]))); }
  catch { return null; }
  if (!head || head.alg !== "RS256" || typeof head.kid !== "string" || !claims || typeof claims !== "object") return null;
  let jwk = await signingKey(keysUrl, head.kid, false);
  if (!jwk) jwk = await signingKey(keysUrl, head.kid, true);   // keys rotate: one not seen yet means fetch the set again
  if (!jwk) return null;
  const key = await crypto.subtle.importKey("jwk", { kty: jwk.kty, n: jwk.n, e: jwk.e, alg: "RS256", ext: true },
    { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" }, false, ["verify"]);
  let sig;
  try { sig = b64url(parts[2]); } catch { return null; }
  const ok = await crypto.subtle.verify("RSASSA-PKCS1-v1_5", key, sig, new TextEncoder().encode(parts[0] + "." + parts[1]));
  if (!ok) return null;
  const t = now(), aud = Array.isArray(claims.aud) ? claims.aud : [claims.aud];
  if (!issuers.includes(claims.iss) || !aud.some(a => audiences.includes(a))) return null;
  if (typeof claims.exp !== "number" || claims.exp < t - 60) return null;
  if (typeof claims.iat === "number" && claims.iat > t + 300) return null;
  if (typeof claims.sub !== "string" || claims.sub.length < 8 || claims.sub.length > 256) return null;
  return claims.sub;
}

function appleSubject(jwt) { return tokenSubject(jwt, APPLE_KEYS, [APPLE_ISSUER], APP_IDS); }

function googleSubject(env, jwt) {
  const ids = String(env.GOOGLE_CLIENT_ID || "").split(",").map(v => v.trim()).filter(v => v.endsWith(".apps.googleusercontent.com"));
  return tokenSubject(jwt, GOOGLE_KEYS, GOOGLE_ISSUERS, ids);
}

async function profile(_req, env, body, me) {
  const p = cleanProfile(body);
  await env.DB.prepare("UPDATE players SET name = ?, map = ?, stars = ?, flights = ?, icon = COALESCE(?, icon), last_seen = ? WHERE id = ?")
    .bind(p.name, p.map, p.stars, p.flights, p.icon, now(), me.id).run();
  return json({ ok: true });
}

async function add(req, env, body, me) {
  if (await limited(req, "add")) return fail(429, "Too many tries, wait a few minutes");
  const code = validCode(body.code);
  if (!code) return fail(404, "No airport has that code");
  if (code === me.code) return fail(409, "That's your own code");
  const other = await env.DB.prepare("SELECT id, code, name, map, stars, flights, icon, last_seen FROM players WHERE code = ?").bind(code).first();
  if (!other) return fail(404, "No airport has that code");
  // Either side having blocked the other reads as an unknown code, so a block can't be probed or worked round.
  const blocked = await env.DB.prepare("SELECT 1 FROM blocks WHERE (player = ?1 AND blocked = ?2) OR (player = ?2 AND blocked = ?1)")
    .bind(me.id, other.id).first();
  if (blocked) return fail(404, "No airport has that code");
  const counts = await env.DB.prepare(
    "SELECT (SELECT COUNT(*) FROM friends WHERE player = ?1 AND friend = ?2) AS already, " +
    "(SELECT COUNT(*) FROM friends WHERE player = ?1) AS mine, (SELECT COUNT(*) FROM friends WHERE player = ?2) AS theirs")
    .bind(me.id, other.id).first();
  if (counts.already > 0) return fail(409, "Already friends");
  if (counts.mine >= MAX_FRIENDS) return fail(409, "Friend list is full");
  if (counts.theirs >= MAX_FRIENDS) return fail(409, "Their friend list is full");
  const t = now();
  const ins = env.DB.prepare("INSERT OR IGNORE INTO friends (player, friend, added) VALUES (?, ?, ?)");
  await env.DB.batch([ins.bind(me.id, other.id, t), ins.bind(other.id, me.id, t)]);
  return json({ ok: true, friend: publicRow(other) });
}

async function remove(_req, env, body, me) {
  const code = validCode(body.code);
  const other = code ? await env.DB.prepare("SELECT id FROM players WHERE code = ?").bind(code).first() : null;
  if (other) await env.DB.batch(endFriendship(env, me.id, other.id));
  return json({ ok: true });   // also when there was nothing to remove: the list ends up the same
}

// Ends the friendship both ways and stops that player adding this one again (and this one them).
async function block(_req, env, body, me) {
  const other = await byCode(env, body.code);
  if (!other || other.id === me.id) return fail(404, "No airport has that code");
  await env.DB.batch([...endFriendship(env, me.id, other.id),
    env.DB.prepare("INSERT OR IGNORE INTO blocks (player, blocked, added) VALUES (?, ?, ?)").bind(me.id, other.id, now())]);
  return json({ ok: true });
}

// Ends a friendship both ways. The two rows are kept in `former` for three weeks, with when it began and ended: a
// co-op week that had already closed is still counted over the friends each player had then (coopReport).
function endFriendship(env, a, b) {
  const t = now();
  const keep = env.DB.prepare("INSERT OR IGNORE INTO former (player, friend, added, ended) SELECT player, friend, added, ?3 FROM friends WHERE player = ?1 AND friend = ?2");
  const del = env.DB.prepare("DELETE FROM friends WHERE player = ? AND friend = ?");
  return [keep.bind(a, b, t), keep.bind(b, a, t), del.bind(a, b), del.bind(b, a),
    env.DB.prepare("DELETE FROM former WHERE ended < ?").bind(t - FORMER_KEPT)];
}

// A block, plus a note for the developer to look at: the name as it was shown, so it can be cleared or the
// filter extended. One open report per pair.
async function report(req, env, body, me) {
  const other = await byCode(env, body.code);
  if (!other || other.id === me.id) return fail(404, "No airport has that code");
  await env.DB.prepare("INSERT OR IGNORE INTO reports (reporter, reported, name, added) VALUES (?, ?, ?, ?)")
    .bind(me.id, other.id, other.name, now()).run();
  return block(req, env, body, me);
}

async function byCode(env, raw) {
  const code = validCode(raw);
  return code ? env.DB.prepare("SELECT id, name FROM players WHERE code = ?").bind(code).first() : null;
}

async function listFriends(env, me) {
  const [rows] = await env.DB.batch([
    env.DB.prepare("SELECT p.code, p.name, p.map, p.stars, p.flights, p.icon, p.last_seen FROM friends f JOIN players p ON p.id = f.friend " +
      "WHERE f.player = ? ORDER BY p.stars DESC, p.flights DESC, p.name").bind(me.id),
    // At most every five minutes: a write is what the account's daily allowance runs out of first.
    env.DB.prepare("UPDATE players SET last_seen = ?1 WHERE id = ?2 AND last_seen < ?1 - 300").bind(now(), me.id),
  ]);
  return json({ friends: rows.results.map(publicRow) });
}

// The co-op week: stores this player's passengers and best on-time streak for the week (never lowered within it: a
// second device or an older save reporting less leaves the best) and answers with the group's total over them and
// their mutual friends who flew this week, and a head count. For the week's two halves (Sim.Coop: passengers
// together, and a streak at any one airport) it also names who helped: the mutual friend with the longest streak
// and the one who handled the most passengers, by the display names the caller already sees in their friends list.
// The week is the game's (Sim.Week: days since 1970, turning on Monday), which may be one either side of the server's.
//
// A week that has ended (`last` in the reply: the week before the one reported):
//   - its group is the mutual friends the player had when it ended (weekEnd), so adding or removing a friend
//     afterwards changes nothing about it;
//   - reports for it are still taken for COOP_LATE seconds after it ended (`prev` in the body: what the game played
//     offline at the end of that week and could not send), never lowered;
//   - after that it is written to coop_final once and answered from there for good (`final: true`).
async function coopReport(req, env, body, me) {
  if (await limited(req, "coop")) return fail(429, "Too many tries, wait a few minutes");
  const t = now(), current = weekOf(t), week = body.week;
  if (!Number.isInteger(week) || Math.abs(week - current) > 1) return fail(422, "Check the date on your device");
  const passengers = clamp(body.passengers, MAX_PASSENGERS), streak = clamp(body.streak, MAX_STREAK);
  const open = w => t < weekEnd(w) + COOP_LATE;
  const upsert = "INSERT INTO coop (player, week, passengers, streak, updated) VALUES (?, ?, ?, ?, ?) " +
    "ON CONFLICT(player, week) DO UPDATE SET passengers = MAX(passengers, excluded.passengers), streak = MAX(streak, excluded.streak), updated = excluded.updated";
  const nothing = env.DB.prepare("SELECT 1");
  const prev = body.prev && typeof body.prev === "object" && body.prev.week === week - 1 && open(week - 1) ? body.prev : null;
  const mutual = "FROM friends f JOIN friends b ON b.player = f.friend AND b.friend = f.player " +
    "JOIN coop c ON c.player = f.friend AND c.week = ?2 JOIN players p ON p.id = f.friend WHERE f.player = ?1 ";
  // Friendships as they stood at ?3: those still standing that began by then, and those ended since.
  const then = "(SELECT player, friend FROM friends WHERE added <= ?3 UNION SELECT player, friend FROM former WHERE added <= ?3 AND ended > ?3)";
  const [, , , sums, best, top, last, frozen] = await env.DB.batch([
    open(week) ? env.DB.prepare(upsert).bind(me.id, week, passengers, streak, t) : nothing,   // a closed week takes no more
    prev ? env.DB.prepare(upsert).bind(me.id, week - 1, clamp(prev.passengers, MAX_PASSENGERS), clamp(prev.streak, MAX_STREAK), t) : nothing,
    env.DB.prepare("DELETE FROM coop WHERE player = ? AND week < ?").bind(me.id, current - 2),   // old weeks: nothing reads them
    env.DB.prepare(
      "SELECT (SELECT passengers FROM coop WHERE player = ?1 AND week = ?2) AS mine, (SELECT streak FROM coop WHERE player = ?1 AND week = ?2) AS streak, COALESCE(SUM(c.passengers), 0) AS friends, " +
      "COUNT(c.player) AS active FROM friends f JOIN friends b ON b.player = f.friend AND b.friend = f.player " +
      "JOIN coop c ON c.player = f.friend AND c.week = ?2 AND c.passengers > 0 WHERE f.player = ?1").bind(me.id, week),
    env.DB.prepare("SELECT p.name AS name, c.streak AS n " + mutual + "AND c.streak > 0 ORDER BY c.streak DESC, p.name LIMIT 1").bind(me.id, week),
    env.DB.prepare("SELECT p.name AS name, c.passengers AS n " + mutual + "AND c.passengers > 0 ORDER BY c.passengers DESC, p.name LIMIT 1").bind(me.id, week),
    env.DB.prepare(
      "SELECT (SELECT passengers FROM coop WHERE player = ?1 AND week = ?2) AS mine, (SELECT streak FROM coop WHERE player = ?1 AND week = ?2) AS streak, COALESCE(SUM(c.passengers), 0) AS friends, " +
      "COUNT(c.player) AS active, COALESCE(MAX(c.streak), 0) AS friendStreak FROM " + then + " f JOIN " + then + " b ON b.player = f.friend AND b.friend = f.player " +
      "JOIN coop c ON c.player = f.friend AND c.week = ?2 AND c.passengers > 0 WHERE f.player = ?1").bind(me.id, week - 1, weekEnd(week - 1)),
    env.DB.prepare("SELECT mine, total, members, streak, friend_streak AS friendStreak FROM coop_final WHERE player = ? AND week = ?").bind(me.id, week - 1),
  ]);
  const row = sums.results[0] || {}, b = best.results[0] || {}, tp = top.results[0] || {};
  const mine = row.mine || 0, members = Math.min(COOP_MAX_MEMBERS, 1 + (row.active || 0));
  let final = frozen.results[0], settled = !!final;
  if (!final) {
    const l = last.results[0] || {}, lastMine = l.mine || 0;
    final = { mine: lastMine, total: lastMine + (l.friends || 0), members: Math.min(COOP_MAX_MEMBERS, 1 + (l.active || 0)), streak: l.streak || 0, friendStreak: l.friendStreak || 0 };
    if (!open(week - 1)) {     // late reports are over: this is how the week finished, for good
      await env.DB.batch([
        env.DB.prepare("INSERT OR IGNORE INTO coop_final (player, week, mine, total, members, streak, friend_streak, settled) VALUES (?, ?, ?, ?, ?, ?, ?, ?)")
          .bind(me.id, week - 1, final.mine, final.total, final.members, final.streak, final.friendStreak, t),
        env.DB.prepare("DELETE FROM coop_final WHERE player = ? AND week < ?").bind(me.id, current - 3),
      ]);
      settled = true;
    }
  }
  return json({ ok: true, week, mine, total: mine + (row.friends || 0), members, tiers: coopTiers(members),
    streak: row.streak || 0, friendStreak: b.n || 0, streakBy: b.name || "", topName: tp.name || "", topPassengers: tp.n || 0,
    last: { week: week - 1, mine: final.mine, total: final.total, members: final.members, streak: final.streak, friendStreak: final.friendStreak, final: settled } });
}

// A shared challenge shift (the game's CHALLENGE A FRIEND; Core/Sim.Guest.cs has the same three). A page anyone can
// open: it says what the challenge is, opens the game on it (crosswind://shift/<id>) and links both stores. It reads
// and stores nothing, and sets no cookie.
const SHIFTS = {
  bowser: { name: "One Bowser", twist: "One fuel truck for six aircraft. Decide who it goes to first." },
  whiteout: { name: "Whiteout", twist: "Snow: every aircraft is sprayed before it leaves, and the spray has one queue." },
  stands: { name: "Two Stands", twist: "One stand is shut: six aircraft share the other two." },
};
const APP_STORE = "https://apps.apple.com/app/id6833564340", PLAY_STORE = "https://play.google.com/store/apps/details?id=com.rushingtech.crosswind";

function shiftPage(id, s0) {
  // "?s=5240": the sender's score, shown as the one to beat and passed on to the game. Digits only, or it is ignored.
  const target = typeof s0 === "string" && /^[1-9][0-9]{0,4}$/.test(s0) ? Number(s0) : 0;
  const q = target ? "?s=" + target : "";
  const s = Object.hasOwn(SHIFTS, id) ? SHIFTS[id] : null;
  if (!s) return new Response("Not found", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Crosswind challenge shift: ${s.name}</title>
<meta property="og:title" content="Beat my shift: ${s.name}"><meta property="og:description" content="Ninety seconds, six aircraft, the same for everyone. ${s.twist}">
<style>body{margin:0;background:#0d121c;color:#fff;font:18px/1.5 system-ui,sans-serif;display:grid;place-items:center;min-height:100vh}
main{max-width:30rem;padding:2rem}small{color:#5cc7ff;letter-spacing:.08em;font-weight:700}h1{font-size:3rem;line-height:1.05;margin:.3rem 0 1rem;text-transform:uppercase}
p{color:#ffffffd0}a{display:block;margin:.8rem 0;padding:1rem;border-radius:.8rem;text-align:center;font-weight:700;text-decoration:none;color:#fff;background:#1c2634}
a.go{background:#40b86b;font-size:1.3rem}</style></head><body><main>
<small>CROSSWIND · CHALLENGE SHIFT</small><h1>${s.name}</h1>
<p>${s.twist}</p><p>Ninety seconds, six aircraft, the same airport for everyone. No account needed.</p>
${target ? `<p><b>Score to beat: ${target.toLocaleString("en-US")}</b></p>` : ""}<a class="go" href="crosswind://shift/${id}${q}">Play this shift</a>
<p><b>Have Crosswind already?</b> The button above opens this shift in the game. <b>New here?</b> Get the game below, open it once, then come back to this page and tap the button: the link keeps working.</p>
<a href="${APP_STORE}">Get Crosswind for iPhone and iPad</a><a href="${PLAY_STORE}">Get Crosswind for Android</a>
</main></body></html>`;
  return new Response(html, { headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "public, max-age=3600",
    "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'", "X-Content-Type-Options": "nosniff", "Referrer-Policy": "no-referrer" } });
}

function coopTiers(members) {
  const m = Math.max(1, Math.min(COOP_MAX_MEMBERS, members));
  return COOP_BASE.map(b => b * (5 + 4 * (m - 1)) / 5);
}

// Sim.Week: whole days since 1970 (UTC), weeks turning over on Monday (day 0 was a Thursday).
function weekOf(unix) { return Math.floor((Math.floor(unix / 86400) + 3) / 7); }
// The unix second a week ends (UTC): the start of the next one.
function weekEnd(week) { return ((week + 1) * 7 - 3) * 86400; }

// Deleting the account also ends Sign in with Apple for this app (Apple's account-deletion rule): the game sends a
// fresh authorization code with the request, the worker exchanges it for a refresh token and revokes that at once.
// Nothing of it is stored. It needs the app's Sign in with Apple key as secrets (APPLE_TEAM_ID, APPLE_KEY_ID,
// APPLE_PRIVATE_KEY: the .p8's text); without them, or if Apple can't be reached, the account is still erased here
// and the reply says the Apple side was not revoked (`appleRevoked: false`), so the game can tell the player how to
// do it in Settings.
async function del(_req, env, body, me) {
  let appleRevoked = false;
  try { appleRevoked = await revokeApple(env, body && body.code); } catch { appleRevoked = false; }
  // Signed in with Apple on Android: the refresh token kept from that sign-in is revoked (and forgotten either way).
  // Signed in with Apple on Android: the refresh token kept from that sign-in is revoked. If Apple can't be reached it is
  // marked doomed (keyed by the account hash only) and the daily job tries again.
  const mine = await env.DB.prepare("SELECT w.account, w.refresh FROM apple_web w JOIN players p ON p.account = w.account WHERE p.id = ?").bind(me.id).first();
  if (mine) {
    let done = false;
    try { done = await revokeAppleToken(env, mine.refresh, "refresh_token", APPLE_WEB_CLIENT); } catch { done = false; }
    // Matched on the token read, so a sign-in that replaced the row meanwhile is left alone.
    if (done) { appleRevoked = true; await env.DB.prepare("DELETE FROM apple_web WHERE account = ? AND refresh = ?").bind(mine.account, mine.refresh).run(); }
    else await env.DB.prepare("UPDATE apple_web SET doomed = ? WHERE account = ? AND refresh = ?").bind(now(), mine.account, mine.refresh).run();
  }
  await env.DB.batch([
    env.DB.prepare("DELETE FROM coop WHERE player = ?").bind(me.id),
    env.DB.prepare("DELETE FROM coop_final WHERE player = ?").bind(me.id),
    env.DB.prepare("DELETE FROM former WHERE player = ?1 OR friend = ?1").bind(me.id),
    env.DB.prepare("DELETE FROM friends WHERE player = ?1 OR friend = ?1").bind(me.id),
    env.DB.prepare("DELETE FROM blocks WHERE player = ?1 OR blocked = ?1").bind(me.id),
    env.DB.prepare("DELETE FROM reports WHERE reporter = ?1 OR reported = ?1").bind(me.id),
    env.DB.prepare("DELETE FROM sessions WHERE player = ?").bind(me.id),
    env.DB.prepare("DELETE FROM players WHERE id = ?").bind(me.id),
  ]);
  return json({ ok: true, appleRevoked });
}

// Sign in with Apple on Android goes through Apple's web page. The game makes a secret, keeps it, and sends Apple only
// its SHA-256 as the state. Apple posts its answer here (form_post): the identity token is checked, Apple's code is
// exchanged at once for the refresh token deletion will revoke (apple_web), and the token waits in apple_handoff under
// the state for ten minutes. The page then sends the game back through crosswind://signin/apple carrying nothing but the
// state; the game claims the token with POST /v1/apple/claim {handoff: secret}. An app that grabbed the link learns
// only a hash it can't turn back into the secret.
const HANDOFF_FOR = 600;
async function appleReturn(req, env) {
  if (req.method !== "POST") return fail(405, "POST only");
  const text = await req.text();
  if (text.length > 16 * 1024) return fail(413, "Too large");
  const form = new URLSearchParams(text);
  const state = /^[A-Za-z0-9_-]{43}$/.test(form.get("state") || "") ? form.get("state") : "";
  const back = new URLSearchParams({ state });
  const token = form.get("id_token") || "", code = form.get("code") || "";
  // The token must be genuine and for the Services ID. Its nonce (the SHA-256 of "nonce:" + the game's secret, never in
  // the link) is checked when the game claims it, so a token from any other sign-in can't be claimed under this state.
  const sub = !form.get("error") && state ? await tokenSubject(token, APPLE_KEYS, [APPLE_ISSUER], [APPLE_WEB_CLIENT]) : null;
  if (form.get("error") === "user_cancelled_authorize") back.set("error", "cancelled");
  else if (!sub) back.set("error", "failed");
  else {
    let first = "";   // Apple sends the name once, on the very first sign-in
    try { const u = JSON.parse(form.get("user") || "{}"); first = String((u.name && u.name.firstName) || "").slice(0, 40); } catch { first = ""; }
    const t = now();
    await env.DB.batch([
      env.DB.prepare("DELETE FROM apple_handoff WHERE made < ?").bind(t - HANDOFF_FOR),
      env.DB.prepare("INSERT OR IGNORE INTO apple_handoff (state, id_token, name, made) VALUES (?, ?, ?, ?)").bind(state, token, first, t),   // the first answer stands
    ]);
    try {
      // Kept only when Apple's own answer to the code names the same user as the token.
      const tokens = await appleTokens(env, code, APPLE_WEB_CLIENT, new URL(req.url).origin + "/apple/return");
      if (tokens && typeof tokens.refresh_token === "string" && jwtClaims(tokens.id_token).sub === sub)
        await env.DB.prepare("INSERT OR REPLACE INTO apple_web (account, refresh, made) VALUES (?, ?, ?)")
          .bind(await sha256("account:" + sub), tokens.refresh_token, t).run();
    } catch { /* without it the account still works; deletion then says how to revoke by hand */ }
  }
  const link = "crosswind://signin/apple?" + back.toString();
  const attr = link.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
  const page = `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="refresh" content="0;url=${attr}"><title>Crosswind</title>
<style>body{font:17px system-ui,sans-serif;background:#0e2233;color:#fff;text-align:center;padding:64px 24px}a{display:inline-block;margin-top:12px;padding:14px 28px;border-radius:12px;background:#2f8fd8;color:#fff;text-decoration:none;font-weight:600}</style></head>
<body><p>Back to Crosswind&hellip;</p><a href="${attr}">Open Crosswind</a></body></html>`;
  return new Response(page, { headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store", "Referrer-Policy": "no-referrer" } });
}

// The game claims the token Apple's web page sent (see appleReturn) with the secret behind the state; once only.
async function appleClaim(req, env, body) {
  if (await limited(req, "register")) return fail(429, "Too many tries, wait a few minutes");
  if (typeof body.handoff !== "string" || !/^[A-Za-z0-9_-]{43}$/.test(body.handoff)) return fail(400, "Sign in with Apple again");
  const state = await sha256url(body.handoff), nonce = await sha256url("nonce:" + body.handoff);
  const row = await env.DB.prepare("DELETE FROM apple_handoff WHERE state = ? RETURNING id_token, name, made").bind(state).first();
  if (!row || row.made < now() - HANDOFF_FOR || jwtClaims(row.id_token).nonce !== nonce) return fail(404, "Sign in with Apple again");
  return json({ identityToken: row.id_token, name: row.name });
}

const APPLE_TOKEN = "https://appleid.apple.com/auth/token", APPLE_REVOKE = "https://appleid.apple.com/auth/revoke";

async function revokeApple(env, code) {
  if (typeof code !== "string" || code.length < 8 || code.length > 2048) return false;
  if (!env.APPLE_TEAM_ID || !env.APPLE_KEY_ID || !env.APPLE_PRIVATE_KEY) return false;
  const tokens = await appleTokens(env, code, APP_IDS[0], null);
  if (!tokens) return false;
  const token = tokens.refresh_token || tokens.access_token;
  if (typeof token !== "string") return false;
  return revokeAppleToken(env, token, tokens.refresh_token ? "refresh_token" : "access_token", APP_IDS[0]);
}

// Apple's tokens for an authorization code (redirect: the page the code was sent to, for the web flow), or null.
async function appleTokens(env, code, client, redirect) {
  if (typeof code !== "string" || code.length < 8 || code.length > 2048) return null;
  if (!env.APPLE_TEAM_ID || !env.APPLE_KEY_ID || !env.APPLE_PRIVATE_KEY) return null;
  const o = { client_id: client, client_secret: await appleClientSecret(env, client), grant_type: "authorization_code", code };
  if (redirect) o.redirect_uri = redirect;
  const got = await fetch(APPLE_TOKEN, { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded" }, body: new URLSearchParams(o).toString() });
  return got.ok ? got.json() : null;
}

async function sha256url(text) {
  const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text)));
  let bin = ""; for (const b of digest) bin += String.fromCharCode(b);
  return btoa(bin).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
}

// Now and then (see fetch): a Sign in with Apple revocation that failed at deletion (Apple unreachable, marked doomed then) is tried
// again; after thirty days from the deletion the token is dropped either way.
async function retryRevocations(env) {
  const rows = await env.DB.prepare("SELECT account, refresh, doomed FROM apple_web WHERE doomed IS NOT NULL LIMIT 50").all();
  for (const r of rows.results || []) {
    let done = false;
    try { done = await revokeAppleToken(env, r.refresh, "refresh_token", APPLE_WEB_CLIENT); } catch { done = false; }
    if (done || r.doomed < now() - 30 * 86400) await env.DB.prepare("DELETE FROM apple_web WHERE account = ? AND refresh = ?").bind(r.account, r.refresh).run();
  }
}

// A JWT's claims, read without checking the signature: only for tokens already verified, or received straight from Apple.
function jwtClaims(jwt) {
  try { return JSON.parse(new TextDecoder().decode(b64url(String(jwt).split(".")[1]))) || {}; } catch { return {}; }
}

async function revokeAppleToken(env, token, hint, client) {
  if (!env.APPLE_TEAM_ID || !env.APPLE_KEY_ID || !env.APPLE_PRIVATE_KEY) return false;
  const res = await fetch(APPLE_REVOKE, { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ client_id: client, client_secret: await appleClientSecret(env, client), token, token_type_hint: hint }).toString() });
  return res.ok;
}

// The client secret Apple asks for: a short-lived ES256 token signed with the app's Sign in with Apple key.
async function appleClientSecret(env, client) {
  const enc = o => btoa(JSON.stringify(o)).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  const t = now();
  const head = enc({ alg: "ES256", kid: env.APPLE_KEY_ID }), body = enc({ iss: env.APPLE_TEAM_ID, iat: t, exp: t + 300, aud: APPLE_ISSUER, sub: client });
  const pem = String(env.APPLE_PRIVATE_KEY).replace(/-----[A-Z ]+-----/g, "").replace(/\s+/g, "");
  const der = Uint8Array.from(atob(pem), c => c.charCodeAt(0));
  const key = await crypto.subtle.importKey("pkcs8", der, { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
  const sig = new Uint8Array(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, key, new TextEncoder().encode(head + "." + body)));
  let bin = ""; for (const b of sig) bin += String.fromCharCode(b);
  return head + "." + body + "." + btoa(bin).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
}

// ---- helpers ----

async function auth(req, env) {
  const m = /^Bearer ([0-9a-f]{64})$/.exec(req.headers.get("Authorization") || "");
  if (!m) return null;
  const hash = await sha256(m[1]);
  const me = await env.DB.prepare("SELECT p.id, p.code, s.last_used FROM sessions s JOIN players p ON p.id = s.player WHERE s.token = ?").bind(hash).first();
  // Once a day is often enough for when a session was last used.
  if (me && me.last_used < now() - 86400) await env.DB.prepare("UPDATE sessions SET last_used = ? WHERE token = ?").bind(now(), hash).run();
  return me;
}

function publicRow(r) {
  return { code: r.code, name: r.name, map: r.map, stars: r.stars, flights: r.flights, icon: r.icon || 0, lastSeen: r.last_seen };
}

function cleanProfile(b) {
  // The picture is one of a fixed set the game ships (a number, never an upload); anything else is the first. A
  // game from before pictures sends none: null here, which leaves the one already chosen (on another device) alone.
  const icon = b.icon === undefined ? null : Number.isInteger(b.icon) && b.icon >= 0 && b.icon < ICONS ? b.icon : 0;
  return { name: cleanName(b.name), map: cleanText(b.map, MAP_MAX), stars: clamp(b.stars, MAX_STARS), flights: clamp(b.flights, MAX_FLIGHTS), icon };
}

// Keep in step with FriendRules.CleanName (Core/Friends.cs): letters, digits, space and '-._ only (judged one UTF-16
// unit at a time, as C# does), runs of spaces become one, 20 characters at most, "Airport Manager" when nothing is left.
function cleanName(v) {
  if (typeof v === "string" && rude(v)) return DEFAULT_NAME;
  const n = cleanText(v, NAME_MAX) || DEFAULT_NAME;
  return rude(n) ? DEFAULT_NAME : n;
}

function fold(s) {
  let out = "";
  for (const ch of s.toLowerCase()) {
    const c = SWAPS[ch] || ch;
    out += c >= "a" && c <= "z" ? c : " ";
  }
  return out;
}

function rude(s) {
  const words = fold(s.slice(0, 400)).split(" ").filter(w => w !== "");
  const joined = words.join("");
  if (ROOTS.some(r => joined.includes(r))) return true;
  return words.some(w => WORDS.includes(w));
}

function cleanText(v, max) {
  if (typeof v !== "string") return "";
  let out = "";
  const s = v.slice(0, 400);
  for (let i = 0; i < s.length; i++) {
    const c = s[i];
    if (!OK_CHAR.test(c)) continue;
    if (c === " " && (out === "" || out.endsWith(" "))) continue;
    out += c;
  }
  return out.slice(0, max).trim();
}

function clamp(v, max) {
  const n = Math.floor(Number(v));
  return Number.isFinite(n) ? Math.min(Math.max(n, 0), max) : 0;
}

function validCode(v) {
  if (typeof v !== "string") return null;
  const c = v.trim().toUpperCase();
  if (c.length !== CODE_LEN) return null;
  for (const ch of c) if (!ALPHABET.includes(ch)) return null;
  return c;
}

function newCode() {
  const b = crypto.getRandomValues(new Uint8Array(CODE_LEN));
  let s = "";
  for (const x of b) s += ALPHABET[x & 31];
  return s;
}

function randomHex(bytes) {
  return [...crypto.getRandomValues(new Uint8Array(bytes))].map(x => x.toString(16).padStart(2, "0")).join("");
}

async function sha256(s) {
  const d = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  return [...new Uint8Array(d)].map(x => x.toString(16).padStart(2, "0")).join("");
}

async function limited(req, what) {
  const [max, seconds] = LIMITS[what];
  const ip = req.headers.get("CF-Connecting-IP");
  if (!ip) return false;
  if (!salt) salt = crypto.randomUUID();
  const t = now(), key = what + ":" + await sha256(salt + ip);
  if (hits.size > 5000) for (const [k, h] of hits) if (h.until <= t) hits.delete(k);
  let h = hits.get(key);
  if (!h || h.until <= t) { h = { n: 0, until: t + seconds }; hits.set(key, h); }
  return ++h.n > max;
}

function now() { return Math.floor(Date.now() / 1000); }

function json(o, status = 200) {
  return new Response(JSON.stringify(o), { status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
}

function fail(status, error) { return json({ ok: false, error }, status); }
