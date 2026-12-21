# Device pass (v0.29.1 and later)

A 15-minute scripted check on real phones before a build goes to playtesters. The scripted
play-through (`LongOrbit/verify.ps1`) runs on a desktop and cannot judge touch, frame time, sound
through a phone speaker or a notch. This pass does, on two phones:

- **one low-end Android**: 3 to 4 GB of memory, a Mali-G52 / G51, Adreno 5xx or PowerVR GE8xxx
  class GPU (the kind that starts on Low graphics);
- **one iPhone**: any model that runs the current TestFlight build.

The owner runs it and writes the results into the release notes of the build tested (one line per
item: pass, fail with what was seen, or not run and why). A fail on any item marked **gate** holds
the playtest.

## Before you start

1. Install a fresh build:
   - Android: the release-signed App Bundle from the Play Console internal testing track (see
     "Owner actions" below). Uninstall any older Long Orbit first, so the phone has no save and no
     stored settings: the first-launch checks need a clean install.
   - iPhone: the TestFlight build. Delete any older Long Orbit first, for the same reason.
2. Sound on, media volume at about half, no headphones (the speaker is part of the check).
3. Text size and accessibility settings of the phone at their defaults.
4. A stopwatch or the phone's clock: the pass is timed at 15 minutes.

## The pass (about 15 minutes per phone)

| # | Minute | What to do | What must happen |
|---|---|---|---|
| 1 | 0:00 | Launch the app for the first time. | The loading screen shows and fills; the game is playable in under 10 s. **gate** |
| 2 | 0:00 | Watch the intro card, then press Begin. | The card is inside the safe area: nothing under the notch, the camera cut-out, the rounded corners or the home indicator. **gate** |
| 3 | 0:30 | Command tab, Settings card: read Graphics. | Low-end Android: **Low** (chosen on the first launch). iPhone: High unless it has 3 GB of memory or less (the line is 3500 MB as the phone reports it; a 4 GB iPhone reports about 3700-3800 MB). Write down which. |
| 4 | 0:30 | Command tab, About card: read "Last start". | Note the seconds to ready and the slowest step. Over 10 s is a fail. |
| 5 | 1:00 | Survey the first world, settle it, build the Generator and the Extractor as the guide says. | Every tap lands on what it points at the first time; nothing needs a second tap. |
| 6 | 2:30 | Fleet tab: tap the Hold to launch button quickly (a tap, not a hold). | The button does not launch; it gives a small shake (none with Reduced motion) and the line "Keep holding, or tap Launch now" shows under it for a moment. **gate** |
| 7 | 2:45 | Hold the Hold to launch button. | The bar fills in about 0.6 s and the hauler launches, with the "Launched!" toast. On another try or a fresh install, "Launch now" launches with one tap. **gate** |
| 8 | 3:00 | Swipe the bottom sheet up and down on its strip, and press its button. | It moves between Peek, Half and Full, and follows the finger without lag. Scroll a long sheet (Fleet with several haulers): it never jumps back to the top while a price changes. |
| 9 | 4:00 | Colonies tab, then its Upgrades segment. | One row per building and per hauler, the best value on top, affordable rows lit. One tap on a row's Buy buys it, and the list stays where it was. **gate** |
| 10 | 5:00 | Buy the Extractor up to Lv 5 (Next on its card, or the Upgrades view) and wait for it. | The card's ladder at the top counts down ("2 levels to TWIN DRILLS x2"). At Lv 5: the gold-teal breakpoint banner, a short flash, the income under Credits rolling to the new value, the breakpoint sound (two notes and a low thump) clearly audible through the speaker, and a ring pulse at the Extractor if its close-up is open. No toast repeats the banner. **gate** |
| 11 | 7:00 | Top bar: look at the Ore slot while ore sells on arrival. | It shows "+N/s" with "mined" under it, not a 0. |
| 12 | 8:00 | Command tab, Settings: Text size to Larger. | Everything still fits: the top bar, the strip, the sheet and the tab bar do not overlap, and no text is cut off. Set it back. |
| 13 | 9:00 | Settings: Calm mode on, then reach another breakpoint (a hauler to Lv 4 on the Fleet tab is quickest). | The banner shows without the flash and with the softer reward sound. Calm mode off again. |
| 14 | 10:00 | Leave the app running in the home system for 2 minutes, then use it normally. | No stutter you notice. On a phone that started on High, if frames were slow a note "Graphics set to Low for smoother play..." appears once; write down whether it did. It must never appear twice. |
| 15 | 12:00 | Send the app to the background for 30 seconds, then bring it back; then once more for 2 minutes. | It resumes where it was and the sound comes back. After 30 s there is no welcome-back summary; after 2 minutes there is one, with what was earned. |
| 16 | 13:00 | Phone gets warm? Touch the back. | Note warm or hot after 13 minutes. Hot is a fail on the low-end Android at Low graphics. |
| 17 | 14:00 | Rotate the phone; pull down the notification shade and dismiss it. | The game stays portrait and resumes cleanly. |
| 18 | 15:00 | Close the app completely and open it again. | The save is there; Graphics is still what it was (the first-launch choice is made once). |

## What to write in the release notes

```
Device pass, <date>, build <version> (<build number>)
- <phone model>, <OS version>, graphics started on <Low/High>, last start <s> s
  1 pass, 2 pass, 3 Low, ... 10 fail: no sound through the speaker, ...
- <phone model>, ...
```

## Owner actions (agents cannot do these)

- **Play Console internal testing track.** Create the app (id `com.wacns.longorbit`) and an
  upload key. Build the signed bundle with `LongOrbitBuild.BuildAndroidAab` (Unity menu
  LongOrbit > Build Android AAB (signed), or batch mode `-executeMethod
  LongOrbit.EditorTools.LongOrbitBuild.ReleaseAndroidAab`) with these environment variables set
  in the shell that starts Unity: `LONGORBIT_KEYSTORE_PATH`, `LONGORBIT_KEYSTORE_PASS`,
  `LONGORBIT_KEY_ALIAS`, `LONGORBIT_KEY_PASS`. Start Unity with `TEMP` and `TMP` set to a folder
  outside `AppData\Local\Temp` (Gradle cannot open its loopback connection there), and with the NDK
  installed (the bundle must be 64-bit). The keystore stays outside the repository; the build
  never logs or saves the passwords and puts every signing setting back afterwards. Upload
  `Build/Android/LongOrbit.aab` to the internal testing track and add the testers.
- **TestFlight.** Needs an Apple developer account. Export the Xcode project
  (`LongOrbitBuild.SetupAndBuildIOS`) and build it on the macOS runner as for the unsigned IPA,
  with signing and an upload to App Store Connect instead.
- **Then this pass**, then the 15-minute playtest gate with the colleagues.
