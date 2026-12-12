#!/usr/bin/env python3
"""Puts a build on the App Store version and sends it to App Review, with every in-app purchase (run by the Codemagic
job `crosswind-setup` with CROSSWIND_STEPS=submit).

  SUBMIT_BUILD=12              the build number to submit (required: nothing is guessed)
  SUBMIT=yes                   actually do it; without it the script only prints what it would do
  SUBMIT_NOTES="..."           optional notes for the reviewer (replaces the version's review notes)

In order: checks the build is processed and valid; attaches it to the version waiting for review (a new one, or one
App Review rejected); marks the rejected items of an open submission resolved; adds each in-app purchase that is ready
to the submission; then submits (or resubmits) it. Every step reads first and leaves alone what is already right.
"""
import os
import sys

from iap import BUNDLE_ID, call, pages


def main():
    want = os.environ.get("SUBMIT_BUILD", "").strip()
    go = os.environ.get("SUBMIT", "") == "yes"
    notes = os.environ.get("SUBMIT_NOTES", "").strip()
    if not want:
        raise SystemExit("SUBMIT_BUILD (the build number) is required")
    print("MODE", "SUBMIT" if go else "DRY RUN (set SUBMIT=yes to do it)")

    app = [a for a in call("GET", "/v1/apps?filter[bundleId]=%s" % BUNDLE_ID)["data"] if a["attributes"]["bundleId"] == BUNDLE_ID][0]["id"]

    builds = pages("/v1/builds?filter[app]=%s&filter[version]=%s&limit=10" % (app, want))
    if not builds:
        raise SystemExit("No build %s on App Store Connect" % want)
    build = builds[0]
    ba = build["attributes"]
    print("BUILD", want, build["id"], ba.get("processingState"), "expired" if ba.get("expired") else "live")
    if ba.get("processingState") != "VALID" or ba.get("expired"):
        raise SystemExit("Build %s is not ready to submit" % want)

    editable = ("PREPARE_FOR_SUBMISSION", "DEVELOPER_REJECTED", "REJECTED", "METADATA_REJECTED", "INVALID_BINARY", "READY_FOR_REVIEW")
    versions = [v for v in pages("/v1/apps/%s/appStoreVersions?filter[platform]=IOS&limit=20" % app)
                if v["attributes"].get("appStoreState") in editable]
    if not versions:
        raise SystemExit("No iOS version is open for a build (states: %s)" % ", ".join(editable))
    version = versions[0]
    va = version["attributes"]
    print("VERSION", va.get("versionString"), version["id"], va.get("appStoreState"))

    cur = (call("GET", "/v1/appStoreVersions/%s/build" % version["id"], ok404=True) or {}).get("data") or {}
    if cur.get("id") == build["id"]:
        print("  build %s is already on the version" % want)
    else:
        print("  build: %s -> %s" % ((cur.get("attributes") or {}).get("version", "none"), want))
        if go:
            call("PATCH", "/v1/appStoreVersions/%s/relationships/build" % version["id"], {"data": {"type": "builds", "id": build["id"]}})

    if notes:
        detail = (call("GET", "/v1/appStoreVersions/%s/appStoreReviewDetail" % version["id"], ok404=True) or {}).get("data")
        print("  review notes: %s" % ("replace" if detail else "add"))
        if go:
            if detail:
                call("PATCH", "/v1/appStoreReviewDetails/" + detail["id"], {"data": {"type": "appStoreReviewDetails", "id": detail["id"], "attributes": {"notes": notes}}})
            else:
                call("POST", "/v1/appStoreReviewDetails", {"data": {"type": "appStoreReviewDetails", "attributes": {"notes": notes},
                     "relationships": {"appStoreVersion": {"data": {"type": "appStoreVersions", "id": version["id"]}}}}})

    # The open submission: the one App Review sent back, or one being put together; else a new one.
    subs = [s for s in pages("/v1/reviewSubmissions?filter[app]=%s&filter[platform]=IOS&limit=20" % app)
            if s["attributes"].get("state") in ("UNRESOLVED_ISSUES", "READY_FOR_REVIEW")]
    sub = subs[0] if subs else None
    if sub:
        print("SUBMISSION", sub["id"], sub["attributes"].get("state"))
        for it in pages("/v1/reviewSubmissions/%s/items?limit=50" % sub["id"]):
            if it["attributes"].get("state") == "REJECTED":
                print("  item %s: rejected -> resolved" % it["id"][-12:])
                if go:
                    call("PATCH", "/v1/reviewSubmissionItems/" + it["id"], {"data": {"type": "reviewSubmissionItems", "id": it["id"], "attributes": {"resolved": True}}})
    else:
        print("SUBMISSION new, with version", va.get("versionString"))
        if go:
            sub = call("POST", "/v1/reviewSubmissions", {"data": {"type": "reviewSubmissions", "attributes": {"platform": "IOS"},
                       "relationships": {"app": {"data": {"type": "apps", "id": app}}}}})["data"]
            call("POST", "/v1/reviewSubmissionItems", {"data": {"type": "reviewSubmissionItems",
                 "relationships": {"reviewSubmission": {"data": {"type": "reviewSubmissions", "id": sub["id"]}},
                                   "appStoreVersion": {"data": {"type": "appStoreVersions", "id": version["id"]}}}}})

    # In-app purchases ready to go in with it.
    for iap in pages("/v1/apps/%s/inAppPurchasesV2?limit=200" % app):
        a = iap["attributes"]
        if a.get("state") != "READY_TO_SUBMIT":
            print("  purchase %s: %s (left alone)" % (a["productId"], a.get("state")))
            continue
        print("  purchase %s: add to the submission" % a["productId"])
        if go:
            r = call("POST", "/v1/inAppPurchaseSubmissions", {"data": {"type": "inAppPurchaseSubmissions",
                     "relationships": {"inAppPurchaseV2": {"data": {"type": "inAppPurchases", "id": iap["id"]}}}}}, ok409=True)
            if r is None:
                print("    (already in the submission)")

    if go:
        call("PATCH", "/v1/reviewSubmissions/" + sub["id"], {"data": {"type": "reviewSubmissions", "id": sub["id"], "attributes": {"submitted": True}}})
        s = call("GET", "/v1/reviewSubmissions/" + sub["id"])["data"]["attributes"]
        print("SUBMITTED", sub["id"], s.get("state"), s.get("submittedDate"))
    else:
        print("DRY RUN done: nothing was changed")


if __name__ == "__main__":
    sys.exit(main())
