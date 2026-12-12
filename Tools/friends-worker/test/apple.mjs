// A stand-in for Sign in with Apple in the tests: a key pair made here, Apple's key URL answered from it (fetch is
// replaced for that one address), and identity tokens signed with it. Production keys are never involved.
const { privateKey, publicKey } = await crypto.subtle.generateKey(
  { name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" }, true, ["sign", "verify"]);
const jwk = await crypto.subtle.exportKey("jwk", publicKey);
const KID = "test-key";

const realFetch = globalThis.fetch;
globalThis.fetch = async (url, init) => {
  if (String(url) === "https://appleid.apple.com/auth/keys")
    return new Response(JSON.stringify({ keys: [{ kty: "RSA", kid: KID, use: "sig", alg: "RS256", n: jwk.n, e: jwk.e }] }));
  if (String(url) === "https://www.googleapis.com/oauth2/v3/certs")
    return new Response(JSON.stringify({ keys: [{ kty: "RSA", kid: KID, use: "sig", alg: "RS256", n: jwk.n, e: jwk.e }] }));
  return realFetch(url, init);
};

const b64 = data => Buffer.from(data).toString("base64url");

/** An identity token for this Apple user id; claims can be overridden (aud, iss, exp...) and the signing key swapped. */
export async function appleToken(sub, claims = {}, key = privateKey) {
  const t = Math.floor(Date.now() / 1000);
  const head = b64(JSON.stringify({ alg: "RS256", kid: KID }));
  const body = b64(JSON.stringify({ iss: "https://appleid.apple.com", aud: "com.rushingtech.crosswind", sub, iat: t, exp: t + 600, ...claims }));
  const sig = await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, new TextEncoder().encode(head + "." + body));
  return head + "." + body + "." + b64(sig);
}

/** A key Apple never published, for forged tokens. */
export const strangerKey = (await crypto.subtle.generateKey(
  { name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" }, true, ["sign", "verify"])).privateKey;

/** The OAuth web client id the tests give the worker as GOOGLE_CLIENT_ID. */
export const GOOGLE_CLIENT = "1234567890-test.apps.googleusercontent.com";

/** A Google ID token for this Google user id, signed with the same stand-in key. */
export async function googleToken(sub, claims = {}, key = privateKey) {
  const t = Math.floor(Date.now() / 1000);
  const head = b64(JSON.stringify({ alg: "RS256", kid: KID }));
  const body = b64(JSON.stringify({ iss: "https://accounts.google.com", aud: GOOGLE_CLIENT, sub, iat: t, exp: t + 3600, ...claims }));
  const sig = await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, new TextEncoder().encode(head + "." + body));
  return head + "." + body + "." + b64(sig);
}
