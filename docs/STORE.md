# Store, purchases and App Store Connect

App Store Connect app for bundle id `com.rushingtech.crosswind`, team PH4AKDQ4Q7. Nothing here submits the app for
review: that is done on the website when the game is ready.

## In-app purchases

Products are `Sim.Products` (`Assets/Scripts/Core/Sim.Store.cs`); `Tools/appstore/iap.py` has the same list.

| Product id | Type | Price | Contents |
|---|---|---|---|
| crosswind.gems.small | Consumable | $1.99 | 80 gems |
| crosswind.gems.medium | Consumable | $9.99 | 500 gems |
| crosswind.gems.large | Consumable | $19.99 | 1,400 gems |
| crosswind.starter | Non-consumable | $4.99 | Founder's Pack: 300 gems (paid with the purchase only; a restore brings back the crew, not the gems) and a third building crew |
| crosswind.double | Non-consumable | $9.99 | Golden Runway: all income doubled |
| crosswind.warp | Consumable | $0.99 | Time Warp: two hours of income now, and every running timer (builds, research, free crate, market) two hours nearer |
| crosswind.adpass | Non-consumable | $4.99 | Express Lane: every rewarded-advert reward (boost, doubled time away) without watching, same six a day. Added 2026-11-15: not in App Store Connect until `iap.py` runs (the shop hides it until the store offers it) |

Purchases go through `Assets/Scripts/Game/App/Store.cs`: RevenueCat on device (`RevenueCatStore`, compiled when the
package defines `CROSSWIND_REVENUECAT`), a test store with instant pretend purchases in the Editor only
(device builds, TestFlight included, use the App Store sandbox), and nothing at all on a device whose store isn't
working (never free). `Sim.BeginPurchase` notes a
purchase before it starts, `Sim.Grant` pays out once per App Store transaction, and `Sim.ReconcilePurchases` delivers
one that was charged but never reported (a crash, Ask to Buy) at the next launch. `Sim.RestoreOwned` brings the two
one-time products back (EMPIRE > Restore purchases, and automatically on Sign in with Apple).

RevenueCat: project **Crosswind** (`756e2394`), App Store app `app1870f45582`, using the team's in-app purchase key
(8V5W657NH4) and App Store Connect API key (CBXMPCMX4L). Its public Apple SDK key is `RevenueCatStore.ApiKey`
(made to ship in the app). The game buys and restores by product id, so no entitlements or offerings are needed;
import the products in RevenueCat (Product catalog > Products > Import) once they exist in App Store Connect.

## Game Center

`Assets/Scripts/Game/Platform/GameCenter.cs` reports three leaderboards (`crosswind.board.flights`, `.wings`,
`.topdays`) and every in-game achievement (`crosswind.ach.<id>`, points = its gems). They are created from
`docs/appstore/gamecenter.json` (pictures in `docs/appstore/gamecenter/`, painted by `Tools/art/gc_badges.py`);
`GameCenterTests` fails if the file and `Sim.Achievements` drift apart. After adding an achievement: add it to the
JSON, run `gc_badges.py`, run the setup job again.

## Setting App Store Connect up

**TestFlight builds go through Expo** (since 2026-12-10; Codemagic's queue was holding builds for an hour or more):
`Tools/ios-export.sh` from clean main, then `eas build -p ios --profile production --non-interactive --no-wait`
(project @rushingtechnologies/crosswind, `npm install` once). `.eas/build/ios-unity.yml` fetches the stamped export,
runs `Tools/check-export.py`, signs with the project's iOS credentials and uploads to TestFlight with altool
(account-wide EAS secrets `ASC_API_KEY_P8`, `ASC_API_ISSUER_ID`). `app.json`'s version must equal the game's; the build
number is EAS's own counter (`eas build:version:set -p ios` after a build made any other way: it must stay above the
latest on App Store Connect). The Codemagic jobs below stay as the fallback and for the setup scripts.

The App Store Connect API key lives only in the Codemagic app **train** (variable group `ios_credentials`), so the
jobs run there from the train repo's branch `codemagic/crosswind`, reading this (public) repo:

- `crosswind-setup` runs `Tools/appstore/` in order: `capabilities.py` (iCloud, Sign in with Apple, Game Center on
  the app ID), `iap.py` (the five purchases with names, prices, every territory and the review picture
  `docs/appstore/iap_review.png`), `gamecenter.py`, `listing.py` (`docs/appstore/listing.json`: categories, age
  rating, subtitle, description, keywords, URLs, free price, availability, and `docs/appstore/screens/`). Every
  script leaves what is already there alone, so the job is safe to run again. `CROSSWIND_STEPS` picks steps,
  `CROSSWIND_REF` a branch of this repo.
- `crosswind-testflight` downloads the Xcode project exported by `Tools/ios-export.sh` (release asset `ios-latest`),
  numbers the build after the latest one, signs and uploads it for internal testers only. Ask before running it.

Screenshots: Play mode, `GameRoot.Speed = 0` at a good moment, then `Tools/store-shot.sh <iphone|ipad|play> DIR/<device>_N.png`.
`python3 Tools/art/play_shots.py apple DIR` puts the captions on and writes `docs/appstore/screens/` (2868x1320 and 2752x2064); the
`play` ones are kept uncaptioned as `docs/play/raw/phone_N.jpg` (convert the PNGs), which `play_shots.py` without arguments reads. Let the clock run to the hour you want: setting it
empties the stands.

App Privacy (published 2026-11-12 on the website): linked to the player and used for app functionality: Name (the
manager's name friends see), Gameplay Content (airport name, stars, flights shown to friends), User ID (RevenueCat app
user id, the friends account), Purchase History (RevenueCat); not linked, for analytics: Device ID (the hashed
statistics id), Product Interaction (tutorial steps, goals, features tried, layout edits, offers opened, rewarded adverts
finished) and Performance Data (frame rate). No tracking. Purchases are never sent as statistics (that would make Purchase
History an analytics type too). Keep it in step with `docs/privacy.html` and with anything new the game sends.

The age rating answers `userGeneratedContent` no: Apple asks about broad distribution, and a name is only seen by
friends who swapped codes (still screened by `FriendRules.Rude` / the Worker's `rude`, with REMOVE / BLOCK / REPORT on
every friend). The app is offered everywhere
but China mainland (a game with in-app purchases needs an approval number there).

Left for the website before submitting: picking the build, adding the in-app purchases and Game Center items to the
version, review contact and notes.

Site (GitHub Pages, branch `gh-pages`, copied from `docs/`): https://mrnickrushing.github.io/crosswind/ with
`privacy.html` and `support.html`.

## Adverts

Rewarded only, never shown unasked (`Core/Sim.Ads.cs`, `Game/Platform/Ads.cs`, Google AdMob through
`com.google.ads.mobile`, a Swift package in the Xcode project). Two places: DOUBLE IT on the welcome-back card pays
the time away twice over, and "Boost for an advert" in the Empire sheet gives half an hour of double income. Six a
day (`AdsPerDay`), requests non-personalised (`npa`) and family-safe, the SDK starts only once the tutorial is done.
The App ID is in `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`; debug and TestFlight builds use
Google's public test unit (`Telemetry.TestBuild`), App Store builds the game's own (`Ads.LiveUnit`).
