#!/usr/bin/env python3
"""Where Crosswind stands with App Review, read-only (run by the Codemagic job `crosswind-setup` with
CROSSWIND_STEPS=status; it changes nothing in App Store Connect).

Prints the app's versions and their states, every review submission with what it holds and when it was sent, the
latest builds, and the in-app purchases. A submission that never left READY_FOR_REVIEW, or one marked
UNRESOLVED_ISSUES, is the usual reason a review "takes weeks": Apple has nothing to review, or is waiting on an answer.
"""
import sys

from iap import BUNDLE_ID, call, pages


def show(label, items, fields):
    print("\n== " + label)
    if not items:
        print("  (none)")
    for i in items:
        a = i.get("attributes", {})
        print("  " + i["id"] + "  " + "  ".join("%s=%s" % (f, a.get(f)) for f in fields))


def main():
    apps = [a for a in call("GET", "/v1/apps?filter[bundleId]=%s" % BUNDLE_ID)["data"] if a["attributes"]["bundleId"] == BUNDLE_ID]
    if not apps:
        raise SystemExit("No App Store Connect app with bundle id " + BUNDLE_ID)
    app = apps[0]["id"]
    print("APP", app, apps[0]["attributes"]["name"])

    show("App info (the store listing)", pages("/v1/apps/%s/appInfos" % app), ["appStoreState", "state", "appStoreAgeRating"])
    versions = pages("/v1/apps/%s/appStoreVersions?limit=20" % app)
    show("Versions", versions, ["versionString", "platform", "appStoreState", "appVersionState", "createdDate", "releaseType"])
    for v in versions[:3]:
        b = call("GET", "/v1/appStoreVersions/%s/build" % v["id"], ok404=True)
        bd = (b or {}).get("data") or {}
        print("  version %s build: %s" % (v["attributes"].get("versionString"), (bd.get("attributes") or {}).get("version", "none attached")))
        sub = call("GET", "/v1/appStoreVersions/%s/appStoreVersionSubmission" % v["id"], ok404=True)
        print("  version %s legacy submission: %s" % (v["attributes"].get("versionString"), "yes" if sub and sub.get("data") else "no"))

    subs = pages("/v1/reviewSubmissions?filter[app]=%s&limit=20" % app)
    show("Review submissions", subs, ["platform", "state", "submittedDate", "submitted"])
    for s in subs[:5]:
        items = pages("/v1/reviewSubmissions/%s/items?limit=50" % s["id"])
        for it in items:
            rel = {k: (v.get("data") or {}).get("type") for k, v in (it.get("relationships") or {}).items() if isinstance(v, dict) and v.get("data")}
            print("    item %s state=%s %s" % (it["id"], it["attributes"].get("state"), ", ".join("%s" % t for t in rel.values())))

    show("Latest builds", pages("/v1/builds?filter[app]=%s&sort=-uploadedDate&limit=5" % app)[:5],
         ["version", "processingState", "uploadedDate", "expired", "usesNonExemptEncryption"])
    show("In-app purchases", pages("/v1/apps/%s/inAppPurchasesV2?limit=200" % app), ["productId", "inAppPurchaseType", "state"])
    print("\nSTATUS done")


if __name__ == "__main__":
    sys.exit(main())
