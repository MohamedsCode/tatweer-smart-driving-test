# TATWEER Smart Driving Test: final audit of the integrated build

**Date:** 2026-11-22
**Build reviewed:** `master` at `6cdaf4e`. Recent history: `13820f1` perf, `6cdaf4e` UI and intro, and earlier `dd1c41f`, `8e12964` and `1a443e0`. The uncommitted working tree has no script changes.
**Baseline:** [BASELINE_AUDIT.md](BASELINE_AUDIT.md), dated 2026-11-21.

## How to read this audit

### Limits

- **No headset and no Unity.** I read code, settings, test reports and editor captures. I did not run the build, wear it, hear it or time it.
- **Basis tags.** "Observed" means there is evidence in code, settings or a screenshot. "Speculative" means it needs a headset session to confirm.
- **Fresh captures** (2026-11-22) used for this audit:
  - `Artifacts/QA/immersion/*.png`
  - `Artifacts/QA/ui/05/06/07-results*.png`
  - `Artifacts/QA/golden/cabin-merged.png`, `street-merged.png`, `sig-*.png`
- **Stale captures** that predate this build: `Artifacts/QA/uxpass/*` and `Artifacts/QA/tutorial/*`. I did not use them as evidence for the current state.
- **Test results.** All 9 suites pass (151 checks; `Docs/QA/QA_REPORT.md`). The C1 and C2 behaviours are themselves asserted as "passing" by the session test.

### Status labels

| Label | Meaning |
|---|---|
| Fixed | Fixed and verified from evidence. |
| Partly fixed | Some of the issue remains. |
| Open | Not addressed. |
| Not reproduced | Absent in the fresh capture. |
| Pending decision | Deliberately unchanged, waiting on the owner. |

---

## 1. Re-check of every baseline item

| # | Baseline item | Status | Evidence in the integrated build |
|---|---|---|---|
| C1 | Pass verdict ignores serious faults | **Pending decision** | Unchanged: `InstructionManager.cs:353`. `ui/06-results-4of5.png` still shows "Passed" with "Red light x1". A struck pedestrian still lets the drive continue (`PedestrianCrossingController.cs:272-283`). |
| C2 | Collisions not recorded or reported | **Pending decision** | `DrivingSimulator.OnImpact` is unchanged. There is still no collision `ViolationCategory`. |
| C3 | Quest performance never measured; estimate over budget | **Partly fixed** | Max renderers fell from 706 to **449**, still above the file's own 150–300 guide. Triangles are unchanged: average 573k, max **900k**. Mesh data *grew* from 312 to **329 MB**, and CPU-readable mesh data from 38 to **54 MB** (`perf-estimate.md`). There is still no device frame-time data. |
| C4 | Player car is 122 renderers and 296k triangles | **Partly fixed** | Renderers are down to 46 (commit `13820f1`). Triangles are unchanged at about 296k. |
| H1 | UI drawn without a depth test over near cockpit parts | **Partly fixed** | The **HUD is fixed**: it is car-locked at 2.5 m, and the cluster items are depth-tested (`VRHud.cs:9-17`, `245-270`). **Menus are not fixed**: they are still overlays at 1.25 m (`VRMenu.cs:20`) and are now 20% larger (`MenuScale`, `VRMenu.cs:279`). The results card covers the wheel rim (`ui/05-results-success.png`), and the settings card covers the cluster and wheel (`immersion/settings.png`). |
| H2 | Results rows overlap | **Fixed** | Rows are single-line with short failure reasons (`VRMenu.cs:146-152`). `ui/05-07` are clean. |
| H3 | Results copy contradicts itself | **Partly fixed** | Copy stitched from titles is gone ("Review the steps marked red…"). "Every instruction completed safely." still sits above "Road rules: Lane discipline x1" (`ui/05-results-success.png`, `VRMenu.cs:160`). |
| H4 | Legacy `TextMesh` sign lettering renders through the car | **Open** (not re-captured) | The scene still has 28 legacy `TextMesh` components, including the "CORNICHE" wayfinding sign (`DrivingCity.unity` ~370857, `m_Font: {fileID: 0}`). There is no fresh in-cabin capture of that sign. |
| H5 | AI car rendered as shadow only | **Not reproduced** | The Camry renders correctly in `immersion/ai-car.png` (2026-11-22). |
| H6 | No traffic on the scored route | **Open** | Still 8 AI cars on loops away from the route (`immersion-test.txt`). 317 parked cars and walkers add life but no interaction. |
| H7 | No hands or controllers while driving | **Open** | No change. |
| H8 | English only; font has no Arabic | **Open** | Inter is Latin-only. All copy, voice and signs are English. |
| H9 | HDR on, no foveation, 50 m real-time shadows | **Partly fixed** | Foveated rendering is enabled (`OpenXR Package Settings.asset` `m_enabled: 1`; `Rendering/QuestFoveation.cs`). HDR is still on (`Mobile_RPAsset.asset:26`). Shadows still reach 50 m at 1024 (`:46,57`). |
| H10 | Hundreds of small renderers | **Partly fixed** | Signal lamps went from about 130 renderers to 8. Architecture LOD (104 + 51), road detail (13–15 per material) and leaf cards remain (`perf-estimate.md` sample 13). |
| H11 | 1.24 GB build and 312 MB of mesh data | **Open (worse)** | Mesh data is 329 MB, CPU-readable 54 MB. The last build report is still 1,241 MB; the new APK is building. |
| H12 | Instructor silent on safety faults | **Open** | Critical alerts get a chime only (`VRHud.cs:148`). The 20 rule voice clips are still unused. See also new item N2. |
| H13 | Synthesised engine audio (modelled as a V8) | **Open** | Unchanged. The intro chime and engine start are also synthesised at runtime (`IntroSequence.cs:441-455`). |
| H14 | Real brands; Jetta licence not stated | **Open (worse)** | The new intro makes the VW-badged Jetta the hero shot (`immersion/intro-1-title.png`). The scene also contains a "NISMO" label (`WorldBuilder.QACockpit.cs:51,386`; 1 occurrence in `DrivingCity.unity`). The Jetta licence is still missing from the credits (`immersion/settings.png`). |
| M1 | Text below a legible size | **Partly fixed** | Menus are 1.2× larger and the HUD uses an angular type scale (`UiKit.Cap`). The cluster items are now the smallest text in the app (new item N6). |
| M2 | Generic or "AI-template" visual language | **Partly fixed** | Inter, sentence case, graphite surfaces, no pills, glows or shadows. That is a real improvement. In captures, panels still let the bright windscreen scene show through (`ui/05`, `immersion/pause.png`), despite the 96% opacity token. |
| M3 | Empty navigation card between steps | **Fixed** | The navigation chip is hidden between instructions (`VRHud.cs:13-14`). The `hud-warning-*.png` captures confirm it. |
| M4 | Colour-only severity | **Partly fixed** | Alert chips now carry icons. The cluster progress segments are colour-only bars, 2.8 mm tall (`VRHud.cs:266`). |
| M5 | Captions incomplete | **Open** | The spoken prompt is still never displayed. The welcome and intro voice have no text. |
| M6 | Cartoon pedestrians; no reaction when struck | **Open** | The same big-head character appears in `immersion/hud-navigation.png`. |
| M7 | City reads as a mobile-game set | **Partly fixed** | Flags, fountains, walkers, 317 parked cars and wind were added. Still present: flat-colour shop fascias, star-shaped flower sprites (`hud-warning-short.png`), repeated tan blocks, no baked GI. |
| M8 | Dated AI vehicles | **Open** | The Camry XV40 and Patrol Y60 are unchanged. |
| M9 | Infotainment screen in Portuguese, clock at 21:15 | **Open** | "Acesso Rápido" is visible in `golden/cabin-merged.png` and every cockpit capture. |
| M10 | Silent intro; hard cut into the cockpit | **Fixed** | Seat entry happens behind black, with a door sound, needle sweep, engine start and chime (`IntroSequence.cs:9-21`, `ScreenFade.FadeOut/FadeIn`). |
| M11 | New User does not reset comfort settings | **Open** | `DrivingSimulator.cs:138-145` is unchanged. |
| M12 | Reverse selectable by accident on the steering stick | **Open** | Unchanged. The hint now shows only once per session (`DrivingSimulator.cs:399`), so there is less feedback than before. |
| M13 | Unannounced scoring for mirrors and gaps | **Open** | The tutorial is unchanged. |
| M14 | Voice playback unverified | **Open** | `voice-playback.txt` is still deleted. `voice-timeline.txt` is dated 2026-11-20. |
| M15 | Steering wheel visual ratio about 6:1 | **Open** | Unchanged. |
| M16 | Foliage overdraw risk | **Open** | Leaf cards still about 122k triangles, with wind animation. |
| M17 | Results lack detail, date and ID | **Open** | Unchanged. |
| M18 | Settings controls and tutorial skip size | **Partly fixed** | Sentence case. Toggles are still "Label: Value" text buttons. The credits are still a tiny paragraph in Settings. `ControllerTutorial.cs:219` is unchanged (0.045 m button). |
| L1 | Signals turn green within 5 s for the player | **Open** | `regression-run.log` / session test. |
| L2 | Identical pedestrian scenario every run | **Open** | — |
| L3 | Landmark-remodel policy | **Open** | — |
| L4 | No control remapping | **Open** | — |
| L5 | No idle or attract mode; no operator chord | **Partly fixed** | The intro auto-enters after 6 s. The results screen still waits forever. |
| L6 | Project hygiene | **Open** | `Assets/_Recovery/` is still untracked. Stale "Patrol" comments remain. The TMP fallback atlas still changes each run. |
| L7 | Stale QA captures | **Partly fixed** | `immersion` and `ui` are fresh. `uxpass` and `tutorial` are stale. `hud-traffic-light.png` and its test name describe a HUD light that no longer exists. |

**Summary:**

| Status | Count |
|---|---|
| Fixed | 3 (H2, M3, M10) |
| Not reproduced | 1 (H5) |
| Partly fixed | 13 |
| Open | 24 |
| Pending decision | 2 (C1, C2) |

The UI/UX and intro work is genuine progress. The two items that most damage credibility (C1, C2), the lack of a device measurement (C3), and branding and IP (H14) are where they were, or worse.

---

## 2. New issues in the integrated build

### N1. The "Ready" card's key rows print on top of each other

- **Basis:** Observed.
- **Evidence:**
  - `immersion/ready.png` shows "B" written over "Pause", and "Hold right stick" colliding with "Recenter".
  - In `VRMenu.cs:69-72`, each key label is right-aligned in a 0.2 m box centred at x = −0.09 (right edge at +0.01). Each action label is left-aligned in a 0.2 m box centred at x = +0.07 (left edge at −0.03). The boxes overlap by 4 cm.
  - The QA report does not list this.
- **Why it matters:** It is the last card every new user sees before driving, and it looks broken.

### N2. Serious faults can be silently dropped by the notifier

- **Basis:** Observed logic; how often it happens is speculative.
- **Evidence:**
  - "Red light run", "Didn't give way" and "Stop sign missed" are `Tier.Feedback` (`VRHud.cs:81-84`).
  - Feedback is queued for at most 2 s while the instruction voice plays, and then dropped. It is also held back by 4 s spacing and 6–20 s group cooldowns (`VRHud.cs:124-137`).
  - A step failure is suppressed when a serious alert showed within 3 s (`VRHud.cs:109`).
- **Why it matters:** A candidate can run a red light just as the next instruction starts speaking and get no message at all. They only learn about it on the results card, which still says "Passed" (C1).

### N3. In-drive feedback is now too terse

- **Basis:** Observed.
- **Evidence:**
  - Success produces only a haptic pulse plus a cluster segment 2.8 mm tall (`VRHud.cs:106-108`).
  - Failure shows a generic "Step missed" (`VRHud.cs:110`).
- **Why it matters:** A learner gets no audible or visible "well done", and no "why" in the moment. A demo audience sees almost nothing happen when the driver does well. Cutting all copy to three words or fewer has overcorrected.

### N4. The speed limit and progress moved to a small, partly hidden spot

- **Basis:** Observed sizes and capture; occlusion by the wheel is speculative.
- **Evidence (cluster dimensions at about 0.75 m from the eye):**
  - Roundel: 27 mm, with numerals 8.5 mm (about 0.65°).
  - Progress bars: 10.5 × 2.8 mm (about 0.2°, around 4 px on Quest 2) (`VRHud.cs:258-266`).
  - The items are depth-tested, so the wheel rim hides them for some seat heights.
  - The roundel sits on top of the tachometer numerals (`immersion/hud-navigation.png`).
- **Why it matters:** The driver is scored on speeding but now has to look down and past the wheel to learn the limit. The progress indicator is unreadable.

### N5. The HUD chips sit in the near-road band and are anchored only at drive start

- **Basis:** Observed geometry; visibility impact speculative.
- **Evidence:**
  - Chips are centred 4.5° below eye level at 2.5 m. The navigation chip is 0.124 m tall and offset 11° right.
  - For a 1.2 m eye height that covers roughly 12–22 m of road ahead, and on the right, kerb-side lane where crossing pedestrians step out.
  - Chips are 80% opaque, drawn without a depth test, and anchored once by `Anchor()`, which runs only from `SetDrivingOverlayVisible(true)` (`VRHud.cs:200-216`). A seat raise or lower from the pause menu does not re-anchor them.
- **Why it matters:** The design aimed to keep the road clear. On a headset the chips may hide the hazard the test is scoring. After a seat change they can sink into the dash.

### N6. The intro hero shot is a VW, and the composition is weak

- **Basis:** Observed.
- **Evidence (`immersion/intro-1-title.png`, `intro-2-patrol.png`):**
  - A dark grey car sits on a dark grey floor in an empty dark dome.
  - The VW roundel is the brightest detail.
  - The car's roof cuts across the lower part of the logo portal, so the title sits directly on the roofline.
  - The "Enter vehicle (A)" chip floats beside the front wheel at low contrast.
- **Why it matters:** The first branded moment advertises Volkswagen, not TATWEER. The low-contrast staging reads as unfinished rather than premium.

### N7. Alert icons are hard to read

- **Basis:** Observed.
- **Evidence:**
  - The "Collision" icon is two converging arrowheads after a keyline, so it reads as media-player controls (`immersion/hud-warning-long.png`).
  - The "Slow down" icon is a ring after a keyline, so it reads as the letters "IO" (`hud-warning-short.png`; `VRHud.cs:384-391`).
- **Why it matters:** At a two-second glance, icons must be instantly familiar.

### N8. Speedometer numerals overlap, and "NISMO" text is in the scene

- **Basis:** Observed. Where the NISMO label is placed is unverified.
- **Evidence:**
  - "80" and "100" overlap on the rebuilt speedometer (`golden/cabin-merged.png`, `street-merged.png`).
  - The cluster builder places a "NISMO" label (`WorldBuilder.QACockpit.cs:51,386`), and it is present once in the scene.
- **Why it matters:** These are visible at the moment the intro's needle sweep draws attention to the cluster. A Nissan sub-brand inside a VW cockpit is an obvious mismatch.

### N9. Foveation is applied once, during the first 10 s only

- **Basis:** Speculative.
- **Evidence:** `QuestFoveation.cs` disables itself after 10 s.
- **Why it matters:** If the XR display subsystem restarts after the Quest system menu or sleep, the foveation level may revert, and the GPU saving disappears mid-demo.

### N10. Uncommitted URP keyword-prefilter changes

- **Basis:** Observed diff; impact speculative.
- **Evidence:** `git diff Assets/Settings/Mobile_RPAsset.asset` turns `m_PrefilterXRKeywords` and `m_PrefilteringModeForwardPlus` from 1 to 0, and others.
- **Why it matters:** Possible shader-variant growth, which means longer builds, a larger APK and first-use hitches, made by the editor during the build rather than as a decision.

---

## 3. Prioritised backlog (39 items)

Column key:

- **Diff.**: S, M or L difficulty.
- **Perf**: performance cost.
- **Ship?**: required before shipping.

### Critical

| # | Issue | Why it matters | Proposed improvement | Impact | Diff. | Perf | Ship? |
|---|---|---|---|---|---|---|---|
| 1 | **The pass rule ignores serious faults (C1).** Red light, pedestrian struck or wrong-way with 4/5 shows "Passed". *Pending owner decision.* | Any regulator or instructor watching will reject the product on this alone. | Any serious fault means "Not passed", with the reason as the headline. Welcome copy: "Pass with four · no serious faults". Pedestrian contact calls `SafetyStop`. | Very high | S | None | **Yes** |
| 2 | **Collisions are never recorded (C2).** *Pending owner decision.* | Rear-ending a car can still show "Every instruction completed safely". | Add a `Collision` category (serious at 10 km/h or more, or player at fault), list it in results and feed it into item 1. | High | S | None | **Yes** |
| 3 | **No Quest 2 measurement; estimate still over budget (C3).** Max 449 renderers, 900k triangles, 329 MB mesh data. | Dropped frames in a moving car cause nausea, and nothing proves 72 Hz holds. | One OVR Metrics plus Perfetto pass over the route (samples 7 and 13), the intro pavilion and the results screen. Gate on 72 Hz, ≤ 300 draws and GPU time under 12 ms. Then do items 6–8. | Very high | M | n/a | **Yes** |

### High

| # | Issue | Why it matters | Proposed improvement | Impact | Diff. | Perf | Ship? |
|---|---|---|---|---|---|---|---|
| 4 | **"Ready" card text collides (N1).** | Broken text on the last card before every drive. | Use one centred line per key ("**B** Pause", "**Hold right stick** Recenter"), or non-overlapping boxes (key right edge at −0.01, action left edge at +0.01). Add a layout test that compares text bounds. | High | S | None | **Yes** |
| 5 | **Menus are still overlays at 1.25 m over the wheel and cluster (H1, partly fixed).** Now 20% larger. | Stereo depth conflicts with occlusion, causing eye strain. Results and Settings cover the wheel rim. | Dim the cockpit to about 30% while a menu is open, or place menus inside the cabin above the wheel with a depth test. Cap the card height so the bottom edge clears the wheel rim. Shorten Settings (move credits out). | High | M | None | **Yes** |
| 6 | **Player car is still about 296k triangles (C4, partly fixed).** | Half the triangle budget, always on screen, and drawn up to three more times by the mirrors. | Quest cockpit LOD of 40–60k triangles: strip the engine bay, underbody, rear and hidden exterior, and bake AO. Keep the full model for the intro only if the frame budget allows. | Very high | M | Saving | **Yes** |
| 7 | **Remaining render-setting wins (H9 and H10, partly fixed).** HDR is on, shadows reach 50 m, about 155 architecture renderers, leaf-card overdraw. | GPU and CPU time on a tile-based GPU that is already marginal. | HDR off. Shadows at 25–30 m, or baked for the static city. Static-batch or merge architecture per block. Instance foliage and stop wind beyond 30 m. Re-apply foveation on display start or focus regain (N9). | High | S–M | Saving | **Yes** |
| 8 | **Mesh memory grew; build about 1.24 GB (H11, worse).** 329 MB mesh data, 54 MB CPU-readable. | Long installs and cold starts, memory pressure, and store size limits. | Read/Write off on all world and merged meshes. Mesh compression. Drop unused vertex streams. Impostors for the far skyline. Review the keyword-prefilter change (N10). | Medium-high | M | Saving | Yes for the store; no for a sideloaded demo |
| 9 | **Brands and IP (H14, worse; N6, N8).** The VW badge is the intro hero and on the wheel; "NISMO" text; Android Auto and CarPlay tiles and Portuguese text on the infotainment; Jetta licence missing. | Trademark and licence exposure for a government-facing product, plus visible mismatches. | De-badge: replace the grille and wheel roundels with the TATWEER mark. Remove "NISMO". Replace the infotainment texture with a TATWEER route and progress screen. Confirm and credit the Jetta licence. | High (legal) | S | None | **Yes** |
| 10 | **Safety cues are silent, and serious faults can be dropped (H12, N2).** | The driver must read chips mid-junction, and some serious faults never surface at all. | Voice the 4–5 critical cues (red light, pedestrian, collision, serious speeding) with the existing clips. Make serious faults a "must show" tier that waits for the voice instead of expiring. | High | S | None | Yes |
| 11 | **Speed limit and progress are too small or hidden on the cluster (N4).** | The driver is scored on speeding without a readable limit, and progress is invisible. | Cluster roundel at 45 mm or more with numerals at 1° or more. Progress as numbered 1–5 pips at 0.6° or more. Also show the limit for 3 s on the HUD chip when it changes. Check that the wheel does not hide it at all three seat heights. | High | S | None | Yes |
| 12 | **Legacy `TextMesh` signs (H4).** 28 components with a null font. | Lettering can show through the car (seen in the baseline) and may render with no font on device. | Convert them to TMP with the depth-tested SDF material, or bake text into the sign textures. | Medium-high | S | None | Yes |
| 13 | **English only (H8).** | Arabic is expected for an Abu Dhabi licensing product, and road signs there are bilingual. | Arabic and English toggle. Inter plus an Arabic companion font (IBM Plex Sans Arabic or Noto Sans Arabic) with RTL. Arabic voice. Bilingual signs. | High (market) | L | Small | Yes for UAE public use |
| 14 | **No traffic on the scored route (H6).** | No following, gap or blind-spot situations, so the test is thin and the road feels staged. | 4–8 cars on route lanes: a lead car, a follower and oncoming traffic. LOD1 at about 5k triangles each, instanced. | High | M | Moderate | No (strongly recommended) |
| 15 | **No hands or controllers in the cockpit (H7).** | Presence suffers, and grab-steering goes undiscovered. | Show tracked Touch models or gloves, snapped to the rim while gripping, with a rim highlight in reach. | High | M | Small | No |
| 16 | **Synthesised engine modelled as a V8 for a four-cylinder car (H13).** | Sound carries much of driving presence. Synthesis is likely to sound toy-like. *Speculative until heard.* | Listen on device. If it is weak, use recorded four-cylinder loops crossfaded by RPM, plus recorded cabin road noise. | High | M | Small | No |

### Medium

| # | Issue | Why it matters | Proposed improvement | Impact | Diff. | Perf | Ship? |
|---|---|---|---|---|---|---|---|
| 17 | **In-drive feedback too terse (N3).** Success is a haptic only; failure says "Step missed". | No reinforcement and no "why" in the moment, so the demo looks inert. | A short success chip ("Good stop", "Turn completed"). A specific failure chip ("Missed: turn right"). Optional instructor "Well done" voice. | Medium-high | S | None | No |
| 18 | **HUD chips cover the 12–22 m road band and are not re-anchored after seat changes (N5).** | They may hide the pedestrian or stop line being assessed, and can sink into the dash. *Speculative.* | Tune the pitch on a headset (try −2.5° and smaller chips). Move the navigation chip left of centre, away from the kerb lane. Re-anchor on Resume and after a seat change. Fade chips while a pedestrian or crossing is within 30 m. | Medium | S | None | Verify before ship |
| 19 | **Results copy (H3 remnant).** "Completed safely" sits above a listed violation. | Contradictory verdict text. | Say "safely" only when there are zero records. Otherwise "All five completed · 1 minor fault". | Medium | S | None | Yes |
| 20 | **Intro staging (N6).** Low contrast, car occludes the portal, small "Enter" chip. | A weak first impression for a premium reveal. | Raise the portal so the car never crosses the title. Add a warm rim light or brighter floor for separation. A larger "Enter" prompt centred under the car. A TATWEER-badged car (item 9). | Medium | S | Small | No |
| 21 | **Ambiguous alert icons (N7).** | They fail the two-second glance test. | Use conventional symbols: a car-impact pictogram, a speed-limit roundel for "Slow down", and an octagon for stop. Test with 5 people. | Medium | S | None | No |
| 22 | **Captions missing for spoken prompts, welcome and intro (M5).** | Excludes deaf and hard-of-hearing users, and anyone in a noisy booth. | Caption line under the navigation chip while a voice clip plays, with a Settings toggle. | Medium | S | None | No |
| 23 | **New User keeps the previous user's comfort settings (M11).** | The next visitor may start with the vignette off. | Reset vignette, ambience, vibration and reach assist to defaults on New User. | Medium | S | None | Yes (booth) |
| 24 | **Reverse on the steering stick, with less feedback now (M12).** | Unexpected reversing at a stop sign. *Speculative.* | Deliberate input (hold A), a persistent "R" on the HUD chip, and a chime every time. | Medium | S | None | No |
| 25 | **Unannounced mirror, gap and blind-spot scoring (M13).** | Faults the candidate was never taught. | One tutorial step: "Turn your head to check each mirror". One line on the Ready card listing what is assessed. | Medium | S | None | No |
| 26 | **Voice playback unverified (M14).** | The instructor is the product's guide. | Re-run the voice test without skipping and listen on device. Re-record the intro clip instead of seeking 0.85 s into it. | Medium | S | None | Yes |
| 27 | **Cartoon pedestrians; no reaction when struck (M6).** | Style clash with the cockpit, and a trivialised serious fault. | 6–10 realistic, locally dressed characters. Startle or stumble animation and a horn on contact. | Medium-high | M | Small | No |
| 28 | **City art (M7 remainder).** Flat shop fascias, star-sprite flowers, repeated blocks, no baked GI. | The world lags the cockpit's fidelity. | Baked GI and AO (also a perf win), a bilingual sign atlas, real planting cards and façade variants. | High | L | Neutral or saving | No |
| 29 | **Dated AI vehicle models (M8).** | Fidelity mismatch with the cockpit, and missing local cues such as taxis. | 4–6 contemporary low-poly models including an Abu Dhabi taxi, mostly white and silver. | Medium | M | Small | No |
| 30 | **Results lack detail, date and ID (M17).** | Not actionable, and the operator can't trace a result to a visitor. | A "Details" page listing each fault with severity, where it happened and a tip. Date, time and session code. Local JSON log. | Medium | M | None | No |
| 31 | **Menu panels look translucent over the bright windscreen in captures (M2 remainder).** | Legibility, and inconsistency with the 96% token. *Cause unknown.* | Check the overlay shader's alpha and MaterialPropertyBlock colour path. Make menu surfaces fully opaque. | Medium | S | None | No |

### Low

| # | Issue | Why it matters | Proposed improvement | Impact | Diff. | Perf | Ship? |
|---|---|---|---|---|---|---|---|
| 32 | Speedometer "80" and "100" numerals overlap (N8). | Visible during the needle-sweep moment. | Fix the dial label radius or step in `WorldBuilder.QACockpit.cs:309-337`. | Low | S | None | No |
| 33 | Steering wheel visual ratio about 6:1 (M15). | Grab-steering may feel twitchy. *Speculative.* | Visual lock of about 450°, with grab-steering mapped to it. | Medium | S | None | No |
| 34 | Settings toggles are text; credits unreadable; tutorial Skip button 0.045 m (M18). | Weak affordances, a tiny hit target, and an illegible legal notice. | Switch or segmented controls, an "About" page, and all buttons 0.056 m or taller. | Low-medium | S | None | No |
| 35 | Signals always turn green within 5 s; identical pedestrian scenario (L1, L2). | Repeat users learn the test. | "Exam mode" with real signal cycles, and randomised pedestrian side and timing. | Low | S | None | No |
| 36 | No idle return from Results; no controller operator chord (L5). | Booth throughput. | Return to the intro after 60 s idle; a both-grips + B hold for New User. | Low | S | None | No |
| 37 | Left-handed users cannot remap controls (L4). | Accessibility. | Add a "Swap hands" setting. | Low | S | None | No |
| 38 | Stale captures and test names: `uxpass`, `tutorial`, and the "Traffic-light HUD" test/capture describing a removed feature (L7). | Reviewers judge the wrong build, and the test name no longer describes what it checks. | Regenerate all captures from one commit with the hash stamped in. Rename the test to "signal state tracking". | Low | S | None | No |
| 39 | Hygiene (L6, N10). Untracked `_Recovery/`, stale "Patrol" comments, fallback-atlas churn, uncommitted keyword-prefilter edit. | Build noise and risk. | Clean up, and commit or revert the URP asset change deliberately. | Low | S | None | No |

---

## 4. Bottom line

- **Improved:** The UI is now calm and typographically sound. The HUD no longer fights the cockpit. The results card is clean. The intro has a proper seat entry through black. Performance work removed a third of the draw calls.
- **Must do before a live external demo:**
  - Decide C1 and C2.
  - Fix the Ready card collision (item 4).
  - De-badge VW and NISMO and replace the Portuguese infotainment (item 9).
  - Do one Quest 2 measurement session (item 3).

  Each of these is visible to every user, or would undermine an evaluator's trust in the score.
