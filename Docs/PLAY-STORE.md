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
Package `com.adiachar.realgridgp` (permanent once uploaded), ARM64 only, IL2CPP, min API 23, target API = newest installed SDK, no ads/analytics/network code, no special permissions (only Handheld.Vibrate). Version name 0.1.0 in BuildScript.

## Console steps (Adi only)
1. Create Play Console developer account ($25, ID verification). Personal accounts: closed test with 12+ testers for 14 days before production.
2. Create app "Real Grid GP", Game, Free. Declare: no ads, no in-app purchases.
3. Content rating questionnaire (racing, no gambling, no user content; expect PEGI 3 / Everyone).
4. Data safety: collects no data, shares no data (the game keeps saves on the device only).
5. Privacy policy URL (text below, host it on a public page, e.g. GitHub Pages).
6. Store listing: icon 512x512, feature graphic 1024x500, 2-8 phone screenshots (landscape), short + full text (below).
7. Upload AAB to Closed testing, add testers, run 14 days, then apply for production.

## Privacy policy (draft)
Real Grid GP does not collect, send or share any personal data. The driver name and country you type in, your game progress and your settings are saved only on your device, and you can change them on the Driver page at any time. The game has no ads, no analytics and no account. Contact: adithyaacharya710@gmail.com. (Adi: confirm you want that email public.)

## Listing text (draft, made-up names only)
Title: Real Grid GP
Short (80): Drive open-wheel race cars with real handling, rival AI and a full career.
Full: Race single-seater cars on detailed circuits. Realistic grip, tyre wear and ERS, smart rivals, qualifying, race weekends and a career season. Runs smoothly on phones, with no ads and no purchases.

## IP safety audit (2026-12-08, code read only, nothing changed)
Not legal advice. Goal: nothing in the game, listing, icon, screenshots or video may use real marks.
Risks found (player-visible), in order:
1. **Car model**. The RG-01 sidepods and engine cover were reshaped from Tyler_Dave’s "2026 Ferrari SF-26" (Sketchfab, CC BY 4.0). The underlying mesh remains an adaptation. Keep the attribution in CarModel.CarCredit and the README. Review remaining likeness and branding before publication. Recapture store media that shows the previous body.
2. **Real place names in text**: `Story.cs` (Thunder Hills, Marina, Greenwood, Parkside, the uphill esses, Sand Dunes, Red Hill), `Season.GpNames`, `MenuUI` country names. Names of places are mostly OK, but "Marina Grand Prix"-style strings are not: `PreRace.cs` builds "<name> Grand Prix". Use made-up circuit names in the UI and store text.
3. **Track layouts** are real circuits (TUM racetrack data). Layouts are not copyright, but real circuit names and logos are marks. Keep the layouts, rename them.
4. **"F1" / "F2" / "F3" classes** (`DebugShots`, class picker) and the old name "F2 Racing": Formula 1/2/3 are FIA/FOM marks. Rename classes (e.g. Class A/B/C or Junior/Pro/Elite) and never write F1/Formula in the listing, tags or screenshots.
5. **Brand words** only appear in code comments (the tyre maker, the brake maker, Alpine Ring, driver names): harmless, but not in any visible text. Check textures/signage in-game once (trackside boards, tyre sidewalls).
6. **Third-party assets** (Rocketbox MIT, Sketchfab CC BY, Quaternius): credits must stay in the in-game credits screen; check each licence allows commercial use.
7. Team names already look made up (Argent, Raske...). Keep it that way; do not use real driver names.
Store listing: no "F1", "Formula", "FIA", team or circuit names, and no "Real Racing" wording.
Listing: do not mention multiplayer or online racing (the Online panel is locked, no backend).
