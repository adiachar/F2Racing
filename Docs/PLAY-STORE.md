# Google Play release (owner: Adi; prepared by the "Publish on Play Store" thread)

## Build the signed AAB (on the laptop, Unity 6000.0.85f2)
Needs an **upload keystore** (created once; keep the file + passwords private, never in the repo).
```
keytool -genkeypair -v -keystore F2Racing-upload.jks -alias f2upload -keyalg RSA -keysize 2048 -validity 10000
set F2_AAB=1
set F2_KEYSTORE_PATH=D:\keys\F2Racing-upload.jks
set F2_KEYSTORE_PASS=...   set F2_KEY_ALIAS=f2upload   set F2_KEY_PASS=...
set F2_VERSION_CODE=1      (+1 for every upload)
Unity.exe -batchmode -quit -projectPath D:\f2racing -buildTarget Android -executeMethod BuildScript.Build -logFile build.log
```
Output: `build/Android/F2Racing.aab`. Turn on **Play App Signing** in the Console (Google keeps the real signing key; ours is only the upload key).

## Already fine
Package `com.adiachar.f2racing`, ARM64 only, IL2CPP, min API 23, target API = newest installed SDK, no ads/analytics/network code, no special permissions (only Handheld.Vibrate). Version name 0.1.0 in BuildScript.

## Console steps (Adi only)
1. Create Play Console developer account ($25, ID verification). Personal accounts: closed test with 12+ testers for 14 days before production.
2. Create app "F2 Racing", Game, Free. Declare: no ads, no in-app purchases.
3. Content rating questionnaire (racing, no gambling, no user content; expect PEGI 3 / Everyone).
4. Data safety: collects no data, shares no data (the game keeps saves on the device only).
5. Privacy policy URL (text below, host it on a public page, e.g. GitHub Pages).
6. Store listing: icon 512x512, feature graphic 1024x500, 2-8 phone screenshots (landscape), short + full text (below).
7. Upload AAB to Closed testing, add testers, run 14 days, then apply for production.

## Privacy policy (draft)
F2 Racing does not collect, store on a server, or share any personal data. Game progress and settings are saved only on your device. The game has no ads, no analytics and no account. Contact: adithyaacharya710@gmail.com. (Adi: confirm you want that email public.)

## Listing text (draft, made-up names only)
Title: F2 Racing
Short (80): Drive open-wheel race cars with real handling, rival AI and a full career.
Full: Race single-seater cars on detailed circuits. Realistic grip, tyre wear and ERS, smart rivals, qualifying, race weekends and a career season. Runs smoothly on phones, with no ads and no purchases.
