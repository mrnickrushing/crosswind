# Crosswind on Android and Google Play

Play Console app **Crosswind: Airport Tycoon**, package `com.rushingtech.crosswind` (the iOS bundle id; it can never
change), app id 4974921376657914088, developer account 8452083795924983652. Created 2026-12-10.

## Building the bundle

`Tools/android-build.sh` (read its header) runs Unity in batch mode from a second checkout, `../crosswind-android`, so
the open Editor stays on iOS. `Crosswind.EditorTools.AndroidBuild.Build` applies every Android setting first
(`AndroidBuild.Settings`: IL2CPP, ARM64, API 24 to 36, classic Activity, custom manifest and Gradle templates,
launcher icons), signs with the upload key from `~/.android-keys/crosswind-upload.properties` and wipes the key from
the project settings afterwards. Output: `android/crosswind.aab` and `android/build.log` (both ignored by git).
Version code = number of commits. A first build takes about half an hour (IL2CPP); later ones a few minutes.

Upload: `play-publish upload com.rushingtech.crosswind android/crosswind.aab --track internal` (the Play API key is
`~/.android-keys/play-api.json`). Listing text and pictures are in `~/Documents/google-play/crosswind`
(`play-publish listing`, `play-publish images`); the product list is in `~/Documents/google-play/products.json`
(`play-products create com.rushingtech.crosswind`, once a bundle is uploaded).

## What differs from the iPhone game

- **Purchases**: RevenueCat, Play Store app in the Crosswind project (`RevenueCatStore.GoogleKey`). Play has only
  "one-time products", so their kind is set in RevenueCat. The Play service-account JSON
  (`~/.android-keys/revenuecat-play.json`) is uploaded and valid; the seven products are imported (starter, double and
  adpass non-consumable, the rest consumable).
- **Adverts**: AdMob app "Crosswind Android" `ca-app-pub-2509790196257770~3512660474`, rewarded unit
  `.../5895281230` (`Ads.cs`); debug builds use Google's Android test unit. The manifest removes the advertising-ID
  permissions (non-personalised adverts): Play Console's "uses an advertising ID" is **No**.
- **Reminders**: one channel, permission asked on Android 13+ at the moment iOS asks; status-bar picture
  `Assets/Icon/notification_small.png` (`icon_0` in `ProjectSettings/NotificationsSettings.asset`).
- **Back button** (`Hud.Back.cs`): closes the top layer; with nothing open it sends the game to the background.
- **Photo SHARE** (`Plugins/Android/CrosswindShare.java`): Android's share sheet; on Android 10+ the picture is first
  copied to Pictures/Crosswind.
- **Rating**: the Settings row and the rating card open the Play Store page.
- **Not on Android yet**: the save is on the device only (no iCloud; a Play Games saved game would be its
  counterpart), no Game Center boards, and no friends, co-op week or gifts (the friends service knows players by
  Sign in with Apple; `Hud.Friends` says so). `Device.Android` switches the wording.

## Before production

A personal developer account must run a closed test with 12 testers for 14 days before production opens. App
content was declared on 2026-12-10: privacy policy `https://mrnickrushing.github.io/crosswind/privacy.html`,
adverts yes, no sign-in, advertising ID no, target audience 13 and over, not a government, financial or health app,
data safety from `~/Documents/google-play/data-safety/crosswind.csv`. Content rating (IARC, contact admin@rushingtechnologies.com):
game; alcohol referenced rarely (bar and lounge props); digital purchases including random items (team crates can be
bought with gems); nothing else. Store settings: Game > Simulation, contact admin@rushingtechnologies.com, website
https://mrnickrushing.github.io/crosswind/. 1.0 (167) is rolled out on the internal track (testers only). Data safety: purchase history and an app user
id (RevenueCat), anonymous play statistics (can be turned off), AdMob's data for rewarded adverts; nothing sold, no
tracking, encrypted in transit, deletion through Settings > Erase everything.
