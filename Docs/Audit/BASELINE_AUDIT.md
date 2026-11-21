# TATWEER Smart Driving Test: baseline audit

Date: 2026-11-21. Build reviewed: `master` at `dd1c41f` plus the uncommitted working tree.
Reviewer role: independent creative director and technical reviewer.

## Scope and limits

- **No headset and no Unity.** I could not run the app, play it on a Quest 2, hear any audio, or measure frame times. Every comfort, feel and performance statement below is either read from code or settings, seen in an editor screenshot, or marked **speculative**.
- **Screenshots** are editor captures at desktop resolution from the `Artifacts/QA/` test runners (immersion, ui, uxpass, golden, tutorial). They over-state legibility compared with Quest 2 (about 20 px per degree) and show no controllers or hands. Some are stale and do not match current code: `ui/results-cards.png` and `tutorial/closeup.png` show an older gold-accent theme, and the collision text in `immersion/hud-warning-long.png` differs from `DrivingSimulator.cs:411`.
- **Automated tests** pass 100% (session 18/18, controls 20/20, edge-case 13/13, immersion 16/16, AI safety 25/25, physics 20/20, navigation 4/4, observation 6/6, road-rules self-test 28/28). They prove the logic does what the code intends. They do not prove that the intended behaviour is right. Critical items 1 and 2 are both "passing" tests.
- **Performance figures** come from `Artifacts/Visual/perf-estimate.md`, an editor-side estimate rather than a device measurement.

Each item uses these fields:

- **Basis:** **Observed** (code, settings or screenshot evidence) or **Speculative** (an inference that needs headset verification).
- **Ship-blocker:** whether it must be fixed before shipping or showing the app live.
- **Difficulty:** S is under a day, M is a few days, L is a week or more.

## First impression in one paragraph

The branded intro is clean but silent and generic: a starfield dome, a glowing turntable car and tilted "feature cards" that read like a SaaS landing page. It then cuts straight into a convincing, high-detail VW Jetta cockpit in a sunny boulevard of palms and tan apartment blocks. The cockpit is the strongest asset. The weakest moments:

- Translucent navy menus float over the steering wheel at 1.25 m with depth testing off.
- The results card says **PASSED** after the candidate ran a red light.
- The results rows overlap their own text.
- A road sign's lettering shows through the car's rear-view mirror.
- The scored route has no other traffic on it.

Any one of these would undermine a live demo in front of a licensing or government audience.

---

## Critical

### C1. The pass verdict ignores safety: red lights, hitting a pedestrian, wrong-way driving and serious speeding can all still PASS

- **Evidence:**
  - Pass rule: `bool passed = ok >= route.passThreshold;` (`InstructionManager.cs:353`, threshold 4 at `InstructionRoute.cs:52`).
  - Session test "Run 2 (ran the red light): 4/5 -> Success" (`Artifacts/QA/session-test.txt`).
  - Screenshot `ui/06-results-4of5.png` shows a green **PASSED** badge with "Road rules: Red light x1".
  - Pedestrian contact is recorded and the drive simply continues while "the pedestrian steps back to the kerb" (`PedestrianCrossingController.cs:272-283`).
  - `VRMenu.cs:153-156` even writes "All instructions completed, but a serious violation was recorded" under a PASSED badge.
  - The welcome card promises only "Complete four to pass." (`VRMenu.cs:55`).
- **Why it matters:** This is a driving test. In every real licensing scheme (including the UAE's), any dangerous fault fails the candidate. Passing someone who hit a pedestrian is the single most damaging thing an evaluator could see, and it discredits the whole product.
- **Proposal:**
  - Add disqualifying faults: any `Severity.Serious` record (red light, pedestrian contact, fail-to-yield, wrong way, speeding more than 20 km/h over, collision; see C2) forces **NOT PASSED**, with the reason as the headline.
  - Keep "4 of 5" as a second condition.
  - Update the welcome copy, for example "Complete four of five instructions with no serious faults".
  - On pedestrian contact, call the existing `SafetyStop` (`DrivingSimulator.cs:222`) instead of continuing.
- **Impact:** Very high (credibility). **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed.

### C2. Collisions with cars, walls or kerbs are never recorded or reported

- **Evidence:**
  - `DrivingSimulator.OnImpact` (`DrivingSimulator.cs:398-412`) only lowers the hidden `score` field by 5 and shows a popup.
  - There is no collision `ViolationCategory` (`DrivingViolationManager.cs:32-36`), so the results card and `ShortSummary()` never mention an impact.
  - `score` is not shown anywhere in the results UI (`VRMenu.ShowResults`).
- **Why it matters:** A candidate can rear-end an AI car and see "Every instruction completed safely." This is the second credibility hole after C1.
- **Proposal:** Add `ViolationCategory.Collision`:
  - Serious at 10 km/h or more, or any contact with a vehicle that is the player's fault.
  - Moderate below that.
  - List it on the results card, and feed it into the C1 disqualification rule.
  - Remove or surface the vestigial `score`.
- **Impact:** High. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed.

### C3. Quest 2 performance has never been measured, and the editor estimate is over budget

- **Evidence (`Artifacts/Visual/perf-estimate.md`):**
  - Visible triangles: 571k average, 896k maximum.
  - Renderers: up to 706, before batching. The file's own planning guide is 150 to 300 draw calls.
  - Meshes: 2,580, with 11.27 M vertices and about 312 MB of GPU vertex and index buffers.
- **Other evidence:**
  - The build is 1,241 MB and took 16.5 min (`Artifacts/RoadRules/android-build.txt`).
  - No OVR Metrics, Perfetto or frame-time artefact exists anywhere in `Artifacts/`.
  - Recent commits add more per-frame work: wind-animated leaves, cloud shadows, bird flocks, tyre squeal and echo (`git log`: `1a443e0`, `8e12964`, `dd1c41f`).
- **Why it matters:** Dropped or reprojected frames in a car (constant vection) are the fastest route to nausea, and a sick demo visitor ends the demo. Everything in this audit is secondary to holding 72 Hz on device.
- **Proposal:**
  - Run one device profiling pass on the scored route: OVR Metrics Tool overlay plus a Perfetto or RenderDoc capture at the worst sample (sample 7 or 13).
  - Record GPU and CPU frame time, draw calls and stale frames.
  - Set budgets as a regression gate: at most about 250 draw calls, at most about 600k triangles, and GPU time under 12 ms at 72 Hz.
  - Then work through C4, H9, H10 and H11.
- **Impact:** Very high (comfort). **Difficulty:** M. **Perf cost:** n/a. **Ship-blocker:** yes. **Basis:** Observed (no measurement exists). Whether the app actually misses frame rate is speculative.

### C4. The player's car alone is 122 renderers and about 296k triangles, always on screen

- **Evidence:** `perf-estimate.md` sample 13: "Patrol inspired SUV - /Object 122 (296k tris)". That object is the player-vehicle root: the voice source logs as "Patrol inspired SUV - replaceable vehicle" in `voice-timeline.txt`. The installed model is the Sketchfab "Volkswagen Jetta GLI (2025)" (`VRMenu.cs:209`).
- **Why it matters:** It is about half the average triangle budget and a sixth of the draw calls before a single building is drawn. It is also re-rendered by up to three mirror cameras.
- **Proposal:**
  - Make a Quest-specific cockpit LOD: about 40 to 60k triangles.
  - Strip the engine bay, underbody, rear seats and the exterior hidden from the driver (a `DriverHiddenLayer` already exists).
  - Merge into 6 to 10 meshes with an atlas, and bake interior AO.
  - Keep the high-poly version for the intro turntable only, or swap it there for a lighter exterior.
- **Impact:** Very high (frame time). **Difficulty:** M. **Perf cost:** large saving. **Ship-blocker:** yes. **Basis:** Observed.

---

## High

### H1. Menus and HUD draw over near cockpit parts with depth testing off, so their stereo depth contradicts what the eye sees

- **Evidence:**
  - `UiKit.cs:9-10`: "Overlay materials draw after the scene with depth testing off ... all overlay content sits beyond the windscreen".
  - Menus are placed 1.25 m out (`VRMenu.cs:20`, `263-273`) and the HUD 1.45 m out (`VRHud.cs:18`).
  - Yet in the screenshots they cover objects that are 0.4 to 0.7 m away:
    - The welcome card hides the instrument cluster (`uxpass/welcome.png`).
    - The results and settings cards cover the steering-wheel rim (`ui/05-results-success.png`, `immersion/settings.png`).
    - The speed-limit roundel sits on the A-pillar, and the navigation card sits on the headliner and rear-view mirror (`immersion/hud-navigation.png`).
- **Why it matters:** Stereo depth says "behind the wheel" while occlusion says "in front of the wheel". This produces binocular rivalry and eye strain and is a common reason VR UI "looks blurry" or uncomfortable. The 2D screenshots hide the problem; in the headset it will be obvious.
- **Proposal:**
  - **Menus:** Either place them inside the cabin above the wheel at 0.6 to 0.7 m with depth testing on, or keep 1.25 m and dim the cockpit to about 30% while a menu is open, so nothing near is visible "through" the panel.
  - **HUD:** Constrain all elements to the windscreen's clear aperture (roughly ±14° horizontal and +3 to +8° vertical from the eye point), so no cabin trim ever overlaps them. Alternatively, make speed limit and navigation diegetic, on the cluster or a windscreen HUD plane.
  - Shorten the 0.84 m settings panel so it clears the wheel.
- **Impact:** High (comfort, legibility). **Difficulty:** M. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed (geometry and screenshots). The discomfort itself is speculative but well established.

### H2. Results rows overlap their own text

- **Evidence:**
  - In `ui/05-results-success.png`, `06-results-4of5.png` and `07-results-unsuccessful.png`, row 3 ("Give way at the crossing" plus "You gave way to the pedestrian. Reaction time 1.5 s (slow).") and row 4 in the failed case print the wrapped reason on top of the title.
  - Cause: fixed offsets (`VRMenu.cs:144-145`: title +0.012 and reason −0.015 in a 0.072 m row), with `TextOverflowModes.Overflow` and vertically centred wrapping (`UiKit.cs:304-306`).
- **Why it matters:** The results card is the climax of the experience and the screen people photograph. Overlapping text reads as broken.
- **Proposal:**
  - Cap reasons at one line (about 45 characters) and move reaction time into its own small chip.
  - Alternatively, measure each reason with `GetPreferredValues` and size the rows.
  - Top-align the reason, and add ellipsis overflow as a safety net.
- **Impact:** High. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed.

### H3. Results copy contradicts itself and is clumsily generated

- **Evidence:**
  - "Every instruction completed safely." appears directly above the amber line "Road rules: Lane discipline x1" (`05-results-success.png`). The "safely" check only counts serious faults (`VRMenu.cs:153`).
  - "Practise turn right at the junction, stop sign, then turn left, then try again." is built by concatenating titles (`VRMenu.cs:156`, `07-results-unsuccessful.png`).
  - "(slow)" reaction time is printed on a row marked successful.
  - The violation line is a terse 0.0135 m amber string with no explanation of what "Lane discipline" means (`VRMenu.cs:158`, `DrivingViolationManager.cs:81-87`).
- **Why it matters:** Feedback is the product's educational value. Contradictory or robotic copy makes the assessor look untrustworthy.
- **Proposal:**
  - Write the feedback per outcome: a pass with no faults, a pass with minor faults, a fail on instructions, and a fail on a serious fault (after C1).
  - Use a short, human sentence for each.
  - Show faults as a list of plain-language lines with severity icons, for example "Changed lanes without signalling (minor)".
  - Keep "safely" only when there are zero records.
- **Impact:** High. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed.

### H4. A world sign's lettering renders through the car (no depth test)

- **Evidence:**
  - `uxpass/welcome.png` shows "CORNICHE > CITY CENTRE" floating over the rear-view mirror housing, with its green board hidden behind the bus shelter. The board is visible normally in `golden/sky-a.png`.
  - The text is a legacy `TextMesh` with the default font material (`Editor/AbuDhabiOverhaul.cs:43`; scene object at `DrivingCity.unity:370050`). That material is well known to draw on top of geometry.
- **Why it matters:** Floating text inside the cockpit is an obvious glitch and another stereo conflict.
- **Proposal:**
  - Replace it with TextMeshPro using the standard depth-tested SDF material, or a baked texture on the board.
  - Search the scene for any other `TextMesh` (the legacy `display` and `instructions` fields at `DrivingSimulator.cs:20-21`, and `InstructorWarningManager.subtitle`) and delete the unused ones.
- **Impact:** Medium-high. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes. **Basis:** Observed.

### H5. An AI car appears as a shadow with no body

- **Evidence:** `immersion/ai-car.png` (the "AI car" capture) shows a car-shaped shadow in the middle lane with no vehicle mesh. The Patrol capture (`ai-car-patrol.png`) renders correctly.
- **Why it matters:** If this happens on device, a car is effectively invisible but still physical. That is a safety-test absurdity and a guaranteed demo embarrassment.
- **Proposal:** Check the Camry prefab first:
  - Renderer layer against the head camera's culling mask.
  - Material or shader compatibility with URP Mobile (a shadow-caster pass can survive while the forward pass fails).
  - LOD cull distances.
  - Add an automated "every AI car has at least one visible, enabled renderer in the camera mask" check to the immersion test.
- **Impact:** High if real. **Difficulty:** S to diagnose. **Perf cost:** none. **Ship-blocker:** yes, if reproducible. **Basis:** Observed in the capture. The cause is speculative (it may be a capture-camera artefact).

### H6. The scored route has no traffic, so the city feels empty and the traffic rules rarely trigger

- **Evidence:**
  - `TrafficManager.cs:8-10`: AI loops use "the inner ring and the perimeter, which meet the scored route only at junctions".
  - There are 8 AI cars in total (`immersion-test.txt`).
  - Driver-view screenshots show empty boulevards (`ui/02-driving-hud.png`, `golden/sig-25m.png`), and the aerial view shows one car (`golden/k3-skyline.png`).
- **Why it matters:** A driving test with no car ahead, behind or beside you never exercises following distance, lane changes, gap judgement or blind spots, even though tailgating and blind-spot rules exist (`ObservationMonitor.cs:12-14`). An empty Abu Dhabi boulevard at midday also reads as fake.
- **Proposal:**
  - Add 4 to 8 cars on the scored route's lanes: one lead car that the candidate follows for a stretch, one following, and oncoming traffic on the far carriageway.
  - Add parked cars along kerbs.
  - Use a light LOD1 model (about 5k triangles each) with GPU instancing.
- **Impact:** High (realism, test validity). **Difficulty:** M. **Perf cost:** moderate (more draw calls, so pair with H10). **Ship-blocker:** no, but strongly recommended for any external demo. **Basis:** Observed.

### H7. No hands or controllers are visible in the cockpit while driving

- **Evidence:**
  - Only the tutorial renders controller models (`ControllerTutorial.cs:9`). A code search finds no hand or controller representation for the driving state.
  - Wheel grabbing exists (`SteeringWheelGrab.cs`) but has no visual hand-to-wheel feedback beyond the wheel turning.
- **Why it matters:** Seeing your hands on the wheel is the core presence moment of a VR driving sim. Without it, users don't discover grab-steering, and the cockpit feels like a video.
- **Proposal:**
  - Show tracked Touch controller models, or simple gloved hands.
  - Snap them to the rim while gripping, and show a subtle rim highlight within grab range.
- **Impact:** High (presence). **Difficulty:** M. **Perf cost:** small. **Ship-blocker:** no. **Basis:** Observed (code search; editor screenshots cannot show controllers either way).

### H8. English only: no Arabic UI, voice or road signage, and the font cannot render Arabic

- **Evidence:**
  - All UI strings are hard-coded English (`VRMenu.cs`, `VRHud.cs`, `ControllerTutorial.cs:190-210`).
  - No `UIFont` asset exists in `Resources/UI`, so `UiKit.cs:91-92` falls back to TMP's default Liberation Sans, which has no Arabic glyphs.
  - All 33 voice clips are English (`voice-verify.txt`).
  - The world sign is English only (H4).
  - The project's own art direction says "All signs bilingual Arabic/English" and gives the STOP sign as "قف" (`ABU_DHABI_REFERENCE.md:179-180`).
- **Why it matters:** For an Abu Dhabi driving-test product, Arabic-first is expected by regulators and by many candidates. English-only signage is also inaccurate to the setting.
- **Proposal:**
  - Add an Arabic/English choice on the welcome card.
  - Use a TMP font pair with Arabic shaping and RTL, for example IBM Plex Sans Arabic or Noto Sans Arabic plus a Latin companion.
  - Record Arabic voice clips.
  - Make road signs bilingual, and move all strings into one table.
- **Impact:** High (market fit). **Difficulty:** L. **Perf cost:** a small font atlas. **Ship-blocker:** yes for UAE public or government deployment; no for an internal tech demo. **Basis:** Observed.

### H9. Quest render settings leave easy GPU wins unused

- **Evidence:**
  - HDR is on: `m_SupportsHDR: 1` (`Assets/Settings/Mobile_RPAsset.asset:26`).
  - The OpenXR Foveated Rendering feature is disabled: `m_enabled: 0` (`Assets/XR/Settings/OpenXR Package Settings.asset:537`), and no script sets foveation.
  - Real-time main-light shadows reach 50 m at 1024 resolution (`Mobile_RPAsset.asset:46,57`) across a static city.
- **Why it matters:** Each of these costs GPU time on a tile-based mobile GPU that is already over budget (C3).
- **Proposal:**
  - Turn HDR off.
  - Enable fixed foveated rendering (level High on Quest 2; the periphery is masked by the cockpit anyway).
  - Cut the shadow distance to 25 to 30 m, or bake lightmaps and shadows for the static city and keep real-time shadows for the car and the AI only.
- **Impact:** High (frame time). **Difficulty:** S. **Perf cost:** a saving. **Ship-blocker:** yes. **Basis:** Observed (settings). The size of the saving is speculative.

### H10. Draw calls are spread across hundreds of small renderers

- **Evidence (`perf-estimate.md` sample 13):**
  - Pedestrian signal 68, near-side head 66, overhead head 36, median head 30 renderers (traffic signals alone about 200).
  - Architecture LOD 104 plus 51, and road detail sets of 13 to 15 each.
  - Three mirror cameras each repeat culling and submission (`VehicleMirror.cs:36-53`). They are well configured (no shadows, no MSAA, adaptive refresh), but the cost is per renderer.
- **Why it matters:** CPU render-thread cost on Quest 2 scales with draw calls, and 700 is about 2 to 3 times a comfortable budget.
- **Proposal:**
  - Merge static geometry per city block (static batching or an offline merge; `Rendering/MergedMesh.cs` already exists).
  - Combine each signal assembly into one mesh, and switch lamp states with 3 shared materials or a shader array rather than per-head renderers.
  - Instance palms and leaf cards.
  - Give the mirror cameras a reduced culling mask that drops small props and foliage.
- **Impact:** High. **Difficulty:** M. **Perf cost:** a saving. **Ship-blocker:** yes, as part of C3. **Basis:** Observed.

### H11. Build size (1.24 GB) and mesh memory (312 MB)

- **Evidence:** `android-build.txt` reports "size 1241.4 MB". `perf-estimate.md` reports 11.27 M vertices, about 312 MB of GPU buffers and about 38 MB kept CPU-readable. `Assets/Driving/World` is 611 MB on disk.
- **Why it matters:**
  - Long install and launch times, and memory pressure on the 6 GB Quest 2, which can cause app kills.
  - The Horizon Store requires splitting builds over 1 GB into expansion files.
  - Long cold starts are awkward at a demo booth.
- **Proposal:**
  - Turn Read/Write off on world meshes.
  - Enable mesh compression and drop unused vertex streams (tangents and UV2 where unlit or no normal map).
  - Cull or simplify the distant city and skyline towers (the background seen in `golden/k3-fort.png`) and use impostors for them.
  - Audit ASTC sizes.
- **Impact:** Medium-high. **Difficulty:** M. **Perf cost:** a saving. **Ship-blocker:** yes for store distribution; no for a sideloaded demo. **Basis:** Observed.

### H12. The instructor is silent on safety faults: the driver has to read popups while driving

- **Evidence:**
  - `InstructorWarningManager.cs:58-75`: "Rule alerts are visual only (HUD popup...)". High-priority alerts only play a synthetic alert tone.
  - 20 recorded rule clips in `Resources/Voice/Rules/` are now unused (for example `tl_red_stop`, `ped_giveway`, `speed_l1`).
  - Popups sit 11° above the horizon (`VRHud.cs:43`).
- **Why it matters:** A real instructor says "Stop, red light!" Making a learner read "Missed: the car crossed the stop line on red." mid-junction is unrealistic, pulls the eyes off the road, and excludes low-vision users.
- **Proposal:**
  - Voice the few safety-critical cues (red light, pedestrian, collision, serious speeding) with the existing clips and ducking.
  - Keep minor and observational notes as silent popups.
  - Keep outcome feedback ("Well done") silent, as now.
- **Impact:** High (realism, accessibility). **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### H13. All engine, road and ambience audio is synthesised, and the engine is modelled as a V8 for a four-cylinder car

- **Evidence:**
  - `Tools/Audio/generate_ambience.py:1-7`: "Offline synthesis ... engine: V8 idle harmonics". `generate_vehicle_fx.py` makes the indicator, door and kerb sounds the same way.
  - The car is a Jetta GLI, which has a 2.0 L four-cylinder turbo.
- **Why it matters:** Sound carries at least half of driving presence. Synthesised engines usually read as buzzy or toy-like, and a V8 burble from a compact sedan is wrong for anyone who knows cars. I could not listen, so the quality judgement is speculative. The provenance is observed.
- **Proposal:**
  - Listen on device first.
  - If confirmed, license or source CC0 recordings: a four-cylinder engine at idle, low, mid and high revs, crossfaded by RPM; cabin road noise on asphalt; a real relay click; and a door thunk.
  - Keep the synthesised beds as fallback.
- **Impact:** High (immersion). **Difficulty:** M. **Perf cost:** small (4 to 6 streamed loops). **Ship-blocker:** no. **Basis:** Speculative (quality); Observed (synthesis and the V8 model).

### H14. Real brands and unclear licences: VW logo, Android Auto and CarPlay, and an unlicensed Jetta credit

- **Evidence:**
  - The VW roundel and "GLI" are on the wheel in every cockpit screenshot.
  - The infotainment texture shows "Android Auto" and "Apple CarPlay" tiles (`golden/sky-a.png`).
  - The credits list licences for three models but none for "Volkswagen Jetta GLI (2025) by geyges (Sketchfab)" (`VRMenu.cs:209`).
  - The project's own art direction says "original names only, **no real brands**" (`ABU_DHABI_REFERENCE.md:130`).
- **Why it matters:** Trademark exposure for a commercial or government product, and a possible licence breach if the Jetta model is "Standard" or editorial-only on Sketchfab.
- **Proposal:**
  - Confirm the Jetta's Sketchfab licence and record it in a credits file.
  - De-badge the wheel and grille, replacing the logo with a TATWEER mark or a blank boss.
  - Replace the infotainment texture (see M9).
- **Impact:** High (legal). **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes, before any public or commercial use. **Basis:** Observed.

---

## Medium

### M1. Text is smaller than the design system's own minimum and below comfortable Quest 2 legibility

- **Evidence:**
  - Credits 0.0105 m (`VRMenu.cs:92`).
  - Results reasons 0.014 m and violations line 0.0135 m at 1.25 m (`VRMenu.cs:145,158`).
  - Navigation hint 0.014 m and step counter 0.0135 m at 1.45 m (`VRHud.cs:69,71`).
  - "Press any button to skip" is tiny and grey (`immersion/intro-1-title.png`).
  - The design system minimum is 0.012 m at 0.9 to 1.2 m (`DESIGN_SYSTEM.md:24`), and these elements sit further away than that.
- **Why it matters:** About 0.55° cap height is roughly 11 px on Quest 2: readable only when held still, and blurry in motion. Blue-on-navy hints are worse.
- **Proposal:** Set a floor of about 0.8° cap height (0.018 m at 1.25 m, 0.02 m at 1.45 m). Remove the dim colour from anything under 0.02 m, and cut words rather than shrink type.
- **Impact:** Medium-high. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes, for the results and HUD text. **Basis:** Observed (sizes); legibility estimated.

### M2. The visual language reads as a generic template ("AI-generated" look)

- **Evidence:**
  - Default TMP Liberation Sans (an Arial clone) for everything (M1, H8), next to a custom geometric wordmark in the logo.
  - Every title is uppercase with +16 tracking ("SMART DRIVING TEST", "PAUSED", "SETTINGS", "YOUR RESULT").
  - Translucent navy glass panels at 92% (`VRMenu.cs:254`; the design token says 94%), pill buttons and a glowing accent bar.
  - The intro uses starfield motes, a horizon arc, a glowing turntable and four tilted "feature cards" in marketing voice ("Real Abu Dhabi roads", "Live instructor", "Detailed results") (`immersion/intro-2-patrol.png`).
  - City buildings show through the results card (`05-results-success.png`).
- **Why it matters:** It looks like every other generated dashboard, with nothing distinctly TATWEER or Emirati, and the translucency costs legibility.
- **Proposal:**
  - Pick a real brand type pair with an Arabic companion.
  - Use sentence-case titles, with tracking reserved for the brand line.
  - Make surfaces 97% or more opaque.
  - Use one distinctive motif drawn from the logo's stepped pixels rather than a generic glow.
  - Cut the intro feature cards, or replace them with a single spoken line plus the car reveal.
- **Impact:** Medium-high (perceived quality). **Difficulty:** M. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed (aesthetic judgement).

### M3. Between instructions the navigation card sits empty

- **Evidence:** `immersion/hud-warning-long.png`, `hud-warning-short.png` and `uxpass/hud.png` show a black card containing only step dots and "2/5" or "3/5". `VRHud.cs:311` returns early when no step is active, and `fallbackAction` is empty while driving.
- **Why it matters:** An empty box in the driver's view looks broken, and the candidate doesn't know what to do ("just keep going?").
- **Proposal:** Between steps, either hide the card or show "Follow the road" with a straight-ahead icon and the next step's preview.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes (visible every drive). **Basis:** Observed.

### M4. Severity and progress are shown by colour alone

- **Evidence:**
  - HUD warning tone is shown only by a 1 cm coloured bar (`VRHud.cs:169-187`, `ToneColor`).
  - Progress dots are green, red or blue discs with no shape difference (`VRHud.cs:122-131`).
  - The results card does this right, with tick and cross geometry.
- **Why it matters:** About 8% of men have red-green colour-vision deficiency, so a "missed" and a "well done" popup look the same to them.
- **Proposal:**
  - Add a glyph per tone: ✓ for success, ! for warning, a stop shape for serious. Draw it as geometry, as `UiKit.Tick` and `UiKit.Cross` already do.
  - Use tick and cross dots in the progress row.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### M5. Captions are incomplete

- **Evidence:**
  - The full spoken instruction (`step.prompt`, for example "At the junction ahead, turn right.") is passed to `VRHud.SetProgress(..., objective, ...)` and ignored (`InstructionManager.cs:382-383`, `VRHud.cs:122`).
  - The welcome voice and the intro voice (`DrivingSimulator.cs:97`, `InstructionManager.cs:159`) have no text at all.
- **Why it matters:** Deaf and hard-of-hearing candidates, and anyone in a noisy booth, miss the briefing. The navigation card's two words are not a caption.
- **Proposal:** Show a caption line under the navigation card while any voice clip plays, with a Settings toggle (on by default at demos).
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### M6. Pedestrians are cartoon characters, and hitting one has no visible consequence

- **Evidence:**
  - A big-head stylised figure in `immersion/hud-navigation.png` and `uxpass/hud.png` stands next to the near-photographic VW interior.
  - Only one character model is credited ("Casual Man Character", `VRMenu.cs:209`).
  - On contact, the pedestrian "steps back to the kerb" (`PedestrianCrossingController.cs:272-283`).
- **Why it matters:** The mismatch in style breaks the realism the cockpit sets up. A pedestrian who calmly retreats after being hit trivialises the most serious fault.
- **Proposal:**
  - Use 6 to 10 realistic low-poly characters reflecting Abu Dhabi street life: kandura, abaya, work uniforms, a family with a child.
  - On contact: stop the drive (C1), show a stumble or startle animation, and play a horn or shout.
- **Impact:** Medium-high. **Difficulty:** M. **Perf cost:** small (skinned LODs). **Ship-blocker:** the contact handling, yes (with C1); the art, no. **Basis:** Observed.

### M7. The city reads as a repetitive mobile-game set

- **Evidence:**
  - Copy-pasted tan blocks with flat window-grid textures, and flat lighting with no AO or GI (`golden/k3-skyline.png`, `k3-fort.png`).
  - Star-shaped clip-art flowers (`golden/sig-25m.png`, `ai-car-patrol.png`).
  - Shop fascias are flat colour blocks with white rectangles instead of names (`uxpass/mL.png`).
  - Blown-out white footways (`immersion/ai-car.png`) and large empty sand lots.
  - Up close, the fountains are flat planes (`golden/hq-fountain.png`).
- **Why it matters:** The cockpit raises expectations that the world then fails to meet. This is the second thing every visitor comments on.
- **Proposal:**
  - Bake lightmaps and AO for the static city. This also helps H9.
  - Add a fictional bilingual shop-sign atlas, per the art direction's §2e plan.
  - Replace the flower sprites with bougainvillea and oleander cards.
  - Lower the footway albedo to about 0.5.
  - Fill empty lots with walls, parked cars and construction hoardings.
  - Add 2 to 3 more façade variants with balconies and AC units, per §2d.
- **Impact:** High (visual quality). **Difficulty:** L. **Perf cost:** neutral to positive with baking. **Ship-blocker:** no. **Basis:** Observed.

### M8. AI vehicle models are dated and much lower fidelity than the player's car

- **Evidence:**
  - A 1990s low-poly Nissan Patrol Y60 with flat textures (`immersion/ai-car-patrol.png`) and a Camry XV40 (2006 to 2011).
  - There are no taxis, buses or vans, and the colour mix is not UAE-typical (white and silver dominate there).
- **Why it matters:** The traffic looks like a 2008 mobile game next to a 2025 cockpit, and misses iconic local cues such as Abu Dhabi's silver taxis.
- **Proposal:** 4 to 6 contemporary low-poly vehicles (around 5k triangles at LOD1): a current Patrol or Land Cruiser, a Sunny or Corolla class sedan, an Abu Dhabi taxi, a pickup and a minibus. Mostly white and silver.
- **Impact:** Medium. **Difficulty:** M. **Perf cost:** small. **Ship-blocker:** no. **Basis:** Observed.

### M9. The infotainment screen is in Portuguese and shows 21:15 at midday

- **Evidence:** `golden/sky-a.png`: "Acesso Rápido", "Conectar" and a 21:15 clock, plus Android Auto and CarPlay tiles, under a noon sun.
- **Why it matters:** It is a small detail, but exactly the kind a live audience spots and laughs at. It also signals an unedited downloaded asset.
- **Proposal:** Replace it with a TATWEER screen showing the route map and test progress (diegetic UI that also helps navigation), or a neutral dark screen.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes, for a live demo. **Basis:** Observed.

### M10. The intro is silent and cuts hard into the bright cockpit

- **Evidence:**
  - `IntroSequence.cs` has no audio at all.
  - `Finish()` restores the camera mask and destroys the intro instantly (`IntroSequence.cs:268-275`).
  - `EnterWelcome` only fades if the previous state was not Welcome (`DrivingSimulator.cs:88`), which it is at launch. So the dark intro becomes a sunlit cockpit in one frame.
- **Why it matters:** The first transition is the first impression. A silent intro feels unfinished, and a sudden full-brightness cut is jarring in a headset.
- **Proposal:**
  - Add a 2 to 3 s sonic logo and an ambient swell that crossfades into the city bed.
  - Fade to black, then fade into the cockpit over 0.8 s (`ScreenFade.Blink` with a longer fade-in).
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed (code). The perceived harshness is speculative.

### M11. New User does not reset comfort settings

- **Evidence:** `NewUser()` resets only the seat, tutorial and steering mode (`DrivingSimulator.cs:138-145`). The vignette, ambience, vibration and reach assist persist in PlayerPrefs (`ComfortVignette.cs:30-32`, `VRMenu.cs:81-86`).
- **Why it matters:** If one visitor turns the comfort vignette Off, the next (possibly motion-sensitive) visitor starts without it.
- **Proposal:** Restore all comfort and accessibility defaults on New User.
- **Impact:** Medium (comfort at booths). **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes, for a multi-user demo. **Basis:** Observed.

### M12. Reverse can be selected by accident on the steering stick

- **Evidence:** Gear selection uses the steering thumbstick: pull back past −0.75 for 0.45 s at a standstill (`DrivingSimulator.cs:356-365`). A diagonal down-left push while waiting at the stop sign before the scored left turn can engage Reverse, and the next throttle then backs up.
- **Why it matters:** An unexpected reversal at a junction confuses novices and can cause a collision.
- **Proposal:**
  - Move Reverse to a deliberate input (hold A for 0.5 s, or stick-click plus pull).
  - Show a persistent "R" on the HUD and play a gear chime.
  - Mention it in the tutorial, or omit Reverse from exam mode entirely.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Speculative (needs headset testing).

### M13. Some scored behaviours are never explained to the candidate

- **Evidence:**
  - The candidate is scored on: a mirror glance at least every 45 s, a mirror check before lane changes, blind spots, and a 2-second gap (`ObservationMonitor.cs:6-21`).
  - Glances are detected from head yaw only (Quest 2 has no eye tracking).
  - The tutorial covers only steering, pedals and indicators (`ControllerTutorial.cs:190-210`), and the welcome card only says "Complete four to pass".
- **Why it matters:** A candidate who checks mirrors with their eyes (which is natural) collects "Observation" faults they never heard about.
- **Proposal:**
  - Add a tutorial step: "Turn your head to check each mirror" (detection already exists).
  - List what is assessed on the ready card in one line.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### M14. Instructor voice playback is unverified

- **Evidence:**
  - `Artifacts/QA/voice-playback.txt` is deleted in the working tree.
  - `voice-timeline.txt` shows every clip going from "playing True" to "False" within 20 ms, probably from `TestSkipWaits`.
  - The intro clip is started 0.85 s in to skip its spoken "Welcome." (`InstructionManager.cs:160`), which may clip mid-word.
- **Why it matters:** The voice is the instructor. If clips are cut or clipped on device, the test is unguided.
- **Proposal:**
  - Re-run the voice playback test without skipping and listen on device.
  - Re-record the intro without the greeting rather than seeking into it.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** yes (until verified). **Basis:** Speculative.

### M15. The visual steering ratio is very quick (about 6:1)

- **Evidence:** 200° of wheel lock (`DrivingSimulator.cs:26`) for 33° of road-wheel angle (`VehicleController.cs:49`), against about 14 to 16:1 and about 450 to 540° of lock in a real car.
- **Why it matters:** With grab-steering, small hand movements produce large steering inputs, so it may feel twitchy at 60 km/h. The wheel also visibly under-rotates in tight turns.
- **Proposal:** Raise the visual lock to about 450° and map grab angle on that scale, keeping the current thumbstick response.
- **Impact:** Medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Speculative (feel).

### M16. Foliage overdraw risk

- **Evidence:** About 122k triangles of alpha-tested "Leaf cards" in sample 13 (`perf-estimate.md`). Wind vertex animation was added in `1a443e0`. MSAA is 4x (`Mobile_RPAsset.asset:28`).
- **Why it matters:** Alpha-test plus MSAA on a tile GPU is expensive, and palms fill the screen at kerbside.
- **Proposal:**
  - Check overdraw in a device capture.
  - Use opaque trunk meshes with fewer, larger cards.
  - Disable wind beyond 30 m, and use alpha-to-coverage where it is cheaper.
- **Impact:** Medium. **Difficulty:** M. **Perf cost:** a saving. **Ship-blocker:** no. **Basis:** Speculative.

### M17. Results lack actionable detail and record-keeping

- **Evidence:**
  - Faults are reduced to "Road rules: X x1, Y x1", at most 4 categories, with no where, when or how-to-fix (`DrivingViolationManager.cs:81-87`).
  - There is no date, candidate reference or session ID. The older `ui/results-cards.png` design had a date.
- **Why it matters:** An assessor or a learner can't act on "Lane discipline x1", and a booth operator can't tie a result to a visitor.
- **Proposal:**
  - Add an optional "Details" page listing each fault: plain-language text, severity, a mini-map pin and one tip.
  - Add a date, time and short session code, and save a local JSON log for the operator (the app stays offline).
- **Impact:** Medium. **Difficulty:** M. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### M18. Settings and tutorial controls are inconsistent with the design system

- **Evidence:**
  - Settings uses text toggles ("Comfort Vignette: Normal") with no visible state control, and an unreadable credits paragraph sits inside the panel (`immersion/settings.png`, `VRMenu.cs:77-92`).
  - The tutorial's "Skip Tutorial" button is 0.045 m tall, below the 0.056 m ray-target minimum (`ControllerTutorial.cs:219`, `DESIGN_SYSTEM.md:33`).
- **Why it matters:** These are small hit targets with no affordance, and a legal credit nobody can read.
- **Proposal:**
  - Use switch or segmented controls for the settings.
  - Move the credits to an "About" page at readable size.
  - Make every button at least 0.056 m tall.
- **Impact:** Low-medium. **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

---

## Low

### L1. The world revolves around the candidate at red lights

- **Evidence:** Red lights always turn green within 5 s of the player stopping (`regression-run.log`: "Red-light waits never exceeded 5 s"). The red at instruction 2 is scripted (`InstructionManager.cs:111`).
- **Why it matters:** It keeps the demo flowing but is unrealistic, and a repeat candidate learns it.
- **Proposal:** Add an "exam mode" with real 15 to 30 s cycles, and keep the fast mode for demos.
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L2. The pedestrian scenario is identical every run

- **Evidence:** The pedestrian always steps out at a fixed gap of max(30 m, 3.5 s × speed) (`InstructionManager.cs:233-246`).
- **Proposal:** Randomise the side, the delay (±0.5 s) and the pedestrian model, within the same safe envelope.
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L3. Landmark remodels contradict the art-direction policy

- **Evidence:** A leaning Capital Gate-like tower and the Aldar HQ disc are clearly visible (`golden/k3-skyline.png`, `sig-25m.png`). `ABU_DHABI_REFERENCE.md` §4.1 says accurate representations of documented buildings are "not recommended".
- **Why it matters:** Recognisable landmarks help a sense of place, but they may need permission for commercial use.
- **Proposal:** Make an explicit decision and record it.
- **Difficulty:** S (decision). **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L4. Controls cannot be remapped

- **Evidence:** Right stick steers, right trigger accelerates and left trigger brakes, all fixed (`DrivingSimulator.cs:322-353`). There is no left-handed swap.
- **Proposal:** Add a "Swap hands" setting.
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L5. No idle or attract mode and no headset-side operator reset for booth use

- **Evidence:** The results card waits indefinitely. New User has a keyboard shortcut (N, `DriverInput.cs:34`) but no controller chord.
- **Proposal:**
  - Return to the intro after about 60 s idle on Results or Welcome.
  - Add an operator chord (for example, hold both grips and B for 3 s) for New User.
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L6. Project hygiene

- **Evidence:**
  - `companyName: DefaultCompany` (`ProjectSettings.asset:15`), and the Standalone and iOS IDs are still the URP template's (`:177-178`).
  - `Assets/TutorialInfo/` (template readme) and `Assets/_Recovery/` (16 MB) are still in the project.
  - Stale comments call the car "Patrol" (`IntroSequence.cs:11,21,108`, `SteeringWheelGrab.cs:7`) although the Jetta is shown.
  - The TMP fallback font atlas is modified on every run (`LiberationSans SDF - Fallback.asset` appears in `git status`).
- **Proposal:** Clean these up and set the dynamic atlas to static or "clear on build".
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

### L7. QA screenshot set is partly stale

- **Evidence:** `ui/results-cards.png` and `tutorial/closeup.png` show the old gold theme. The collision text in `immersion/hud-warning-long.png` differs from the code.
- **Why it matters:** Reviewers (including this audit) may judge the wrong build.
- **Proposal:** Regenerate all captures from one commit and stamp the commit hash into each image.
- **Difficulty:** S. **Perf cost:** none. **Ship-blocker:** no. **Basis:** Observed.

---

## What is already good (kept short, for balance)

- **Session robustness:** pause on focus loss or controller loss, the throttle stays inert after Resume, guards against double-press, and rapid restarts leak nothing (`edge-case-test.txt`).
- **Vehicle stability:** collision and kerb behaviour never spins or launches the car, pitch and roll are frozen for comfort, and the visual body motion is 1.2° or less (`physics-test.txt`, `VehicleController.cs:20-21`, `BodyMotionVisual.cs:8`).
- **Comfort:** a comfort vignette with Off, Low and Normal levels, blink-fades on every teleport or recenter, and a lazy-follow HUD (not rigidly head-locked).
- **Signals:** traffic-signal phase safety is verified (0 conflicting frames out of 19,732), and AI cars never run reds.
- **Cockpit:** the cockpit model and working mirrors give a strong sense of being in a car.

## Suggested order of work

1. C1 and C2 (scoring credibility), H2 and H3 (results card). These take about a day and remove the worst live-demo risk.
2. C3 with C4, H9 and H10 (measure on device, then cut the car, the settings and the draw calls).
3. H1 and M1 (UI placement and size), H4, H5, M3 and M9 (visible glitches).
4. H6, H7, H12 and M11 (presence and test validity).
5. H8 and M2 (Arabic and brand typography), M7 (world art pass), H13 (audio).
