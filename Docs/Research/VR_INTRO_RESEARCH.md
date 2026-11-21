# VR intro: research and spec for the vehicle reveal and seat entry

Scope: replace the launch intro (a branded title, then a miniature car spinning in a void) with a short, skippable, comfort-safe sequence: **brand, composed reveal of the real Jetta, "Enter vehicle", a fade into the seat, cockpit wakes up**. Quest 2, URP (Forward path, `Mobile_Renderer.asset:48` `m_RenderingMode: 0`), OpenXR, offline, no video.
Tags: **[V]** = verified in a cited source or in this repo's code. **[I]** = inference or design judgement; tune it on the headset.

## 1. Research findings

**Comfort, camera and transitions**
- [V] Keep head tracking active during pauses and cutscenes: "users should be able to look around" (Oculus Best Practices [R1]). Don't move the camera "without the user's control (even brief shaking or jerking)" [R1]. Meta's 2017 design-patterns article: "No locking or animation of the VR camera". For the car-door scene change, it recommends "cutting to black or instantaneously changing the viewpoint" with "a short black interstitial" [R2].
- [V] Disorientation "most commonly happens when the camera perspective suddenly changes significantly". Use spatial sound during "blink effects or other occlusions" so users keep their bearings. Vignettes "darken or occlude screen edges during movement". Keep accelerations "brief and infrequent". Support seated mode, and default the camera height to the system-reported height [R3].
- [V] Meta's comfort page: avoid "sudden acceleration, rapid direction changes, and unnatural camera movements", and let the user recenter [R4].
- [V] Meta gives **no numeric fade durations** [R2][R3]. XRI's tunnelling vignette uses separate ease-in and ease-out times, to avoid "an abrupt change to the user's field of view" [R5]. The durations in this spec (fade out 0.5 s, hold 0.5 s, fade in 0.7 s) are therefore [I].
- [V] VRC.Quest.Performance.3: show head-tracked graphics within 4 s of launch, or a loading indicator in VR. Logos and progress indicators must not be locked to the face [R6].
- [V] Photosensitivity: no more than 3 flashes in any 1 s (WCAG 2.3.1 [R7]). Xbox XAG 118 counts a 10% luminance change over 20% or more of the screen as a flash [R8].

**Onboarding**
- [V] Meta says to separate the skills users need in their first minutes from everything else, and to make comfort options easy to find. Up to 40% of new adult users play seated for at least 10 minutes in their first month [R9]. [I] So the intro should teach nothing. It sets the scene, and the existing controller tutorial teaches the controls.

**Automotive presentation**
- [V] Unity's Auto Showroom template uses three staging themes: "Luxury" (a minimalist showroom), "Photostudio", and "Light Installation" (abstract lighting that "shows off the material") [R10]. The Lexus real-time work lit the car mainly from an HDRI, plus two point lights for a specular highlight on the logo [R11]. Mazda's pop-up VR placed the car in a plaza among buildings, used time-of-day changes, and offered a user-driven turntable [R12]. GT7's PS VR2 "VR Showroom" lets the player walk around a stationary car in 11 scenes, with switchable lighting and car lights [R13].
- [V] Live car reveals use spots and gobos on the car body to accent its curvature, aim for anticipation without "appearing too flashy", and stage a glimpse first, then the reveal [R14].
- [I] Takeaways for VR: a **stationary car with moving light** beats a turntable (a spinning object fills the view with optic flow and reads as a toy). Use **one fixed viewpoint** at front three-quarter with the driver's door in view. A dark set makes a light sweep readable. In daylight a sweep is invisible. Finish with the car's own lights as a "welcome" greeting, like real cars do on unlock.

**Unity implementation**
- [V] `XROrigin.MoveCameraToWorldLocation` moves the **origin** so that the camera ends up at the target. It does not move the camera [R15]. In Device mode, height comes from the Camera Y Offset, and the offset resets when the user recenters [R16]. This project has no XROrigin component. `DrivingSimulator.Recenter()` does the same job by moving `head.parent` (yaw about the head, then translation) [code, §2].
- [V] `XRInputSubsystem.trackingOriginUpdated` fires **twice** on a system recenter on Quest 2 and 3, so its handler must be idempotent [R17].
- [V] On Quest, Meta says the Forward+ reflection-probe atlas and blending "costs too much", and that plain Forward suits a few dynamic lights [R18]. Unity says realtime probes cost more than baked ones and need time slicing [R19]. The project's URP asset has probe blending, box projection and the atlas all on (`Mobile_RPAsset.asset:54-56`). [I] So use one **baked or custom studio cubemap** for the reveal, no realtime probe, and no bloom or other post effects. Draw "glow" with gradient quads.

## 2. Current implementation (read from code and QA captures)

**Flow.** `DrivingSimulator.Start` (DrivingSimulator.cs:77-83) sets Device tracking (260-265), resets the session, and calls `IntroSequence.Play(EnterWelcome)`. `EnterWelcome` (86-98) does not fade on first entry and does **not recenter**. The welcome panel opens 1.25 m ahead of wherever the head is looking (VRMenu.cs:48-60, 263-273). Start Driving runs the controller tutorial (DrivingSimulator.cs:121-125). `StartSession` (100-116) finally calls `ScreenFade.Blink` and `Recenter()` (102, 105). The XR rig is `head.parent`, a child of the car (DrivingSimulator.cs:72-73). The eye point is 0.25 m above and 0.62 m behind the wheel centre (WorldBuilder.Jetta.cs:101-104). `NewUser` (138-145) and `ExitToMenu` go to the welcome panel with no intro. `RestartSession` is the same as `StartSession` (118).

**Intro timeline** (IntroSequence.cs, `duration` 9 s, line 22). The head camera renders only the UI layer (50). A gradient dome follows the head (65-69, 193). Then:

| Time (s) | Event | Line |
|---|---|---|
| — | 70 light motes, each a separate renderer | 80-92 |
| 0.3-1.7 | Horizon arc sweeps out. The arc mesh is rebuilt every frame with new Lists, so it allocates garbage each frame | 223-224, 334-349 |
| 0.6-1.8 | Logo resolves | 228 |
| 1.6 | Title appears | 233 |
| 3.6-4.7 | Hero block lifts | 228-230 |
| 3.9-5.2 | **Miniature car** rises: a copy of the Jetta exterior meshes at 0.2 scale, on a ring, about 2.35 m away | 109-135, 238-240 |
| 3.9 onwards | Car **spins without stopping** at 14°/s | 241 |
| 4.0-5.25 | Four feature cards appear | 146-149, 247 |
| last 1.0 s | Dome dissolves away | 208, 213 |

- Skip: a fresh press of A, B, X, Y or the trigger after 0.4 s, then a 0.45 s fade (202-205, 260).
- Lighting: two realtime point lights light the miniature (136-142).
- `Finish` restores the culling mask and calls back (269-277).
- `carModel` is the Jetta holder (WorldBuilder.Jetta.cs:188-189).
- Captures: intro-1-title.png shows a centred logo, "SMART DRIVING TEST", the horizon arc and the skip hint. intro-2-patrol.png shows the small white Jetta on a blue ring between four cards.

**Weaknesses**
1. **Content is fixed to the head's position** and follows its heading softly (183-194). Leaning in never brings the user closer to the car, so there is no parallax. This is effectively head-locked content, which conflicts with [R6] and [R1].
2. **A toy car spinning without end**, unrelated to the full-size car the user will sit in. There is no staging, the lighting never changes, and it looks like a dashboard widget.
3. **No real transition into the seat.** The dome cross-dissolves into the cockpit wherever the head happens to be. The seat is first aligned after the tutorial, minutes later. The user is never shown the car from outside and then placed inside it.
4. **Narrative audio is out of order.** The engine loop starts in `AmbientAudio.Start` and is never gated by ignition (AmbientAudio.cs:50-51, 63, 125), so it idles through the intro. The door closes at `StartSession`, after the tutorial (VehicleSounds.cs:62-67).
5. **Small text.** Card body text is 0.026 m at about 2.6 m, roughly 0.57° (about 11 px on Quest 2) [I]. Six text blocks compete for attention.
6. **Wasteful rendering.** About 75 small renderers, garbage allocated every frame, and two point lights for a 0.2-scale model.
7. **Stale naming.** "Patrol" appears in comments and capture names. The Jetta's headlight and taillight meshes are removed at install (WorldBuilder.Jetta.cs:19), so there are no light meshes to animate.

## 3. Spec: new sequence

### 3.1 Principles (all must hold)
- **The camera is never animated.** The rig (`head.parent`) changes only while the fade is fully black. It changes by yaw and translation only, never pitch or roll. Tracking stays 6DoF throughout.
- **Everything is world-locked** (the set, logo, captions and button). The only head-attached element is the `ScreenFade` quad.
- **The car never moves.** It stays parked at its spawn pose (`start` / `startRotation`) with the handbrake on. The light moves, not the car.
- **One viewpoint.** No cuts inside the showroom, and exactly one blink at the seat entry.
- **Skipping means entering.** The skip action is the same as choosing "Enter vehicle". It always goes through the blink, never a hard cut.

### 3.2 Staging: "pavilion" around the real car at spawn
The set is built at runtime from primitives (fewer than 3k triangles and about 10 draw calls). It is centred on the car at its spawn point. During the reveal, the head camera renders only `UI | Showcase`. Showcase is a new user layer (8): the car's renderers are moved onto it at the start and restored at the end. This culls the whole city, traffic and pedestrians, so the reveal is cheaper to render than driving.

| Element | Spec (car-local, +Z forward, Y up) |
|---|---|
| Showcase eye | (-2.9, 1.20, 3.6): front-left three-quarter view, 4.6 m from the car centre, driver's door visible (UAE is left-hand drive). Seated eye height is about 1.2 m, so the floor sits at a believable height [I] |
| Cyclorama | Reuse `GradientDome` with a graphite palette and a warm horizon band. Radius 14 m, **centred on the car** (not the head), unlit, opaque, no shadows |
| Floor | Disc, radius 13 m, URP Lit, near-black, smoothness 0.8. Reflects the studio cubemap. Soft contact-shadow disc under the car (`SoftDisc`, black, alpha 0.6) |
| Architectural frame | A portal 7 m wide and 3.6 m tall, placed 6.5 m behind the car on the eye-to-car line, facing the viewer. Edges are thin emissive strips (unlit HDR colour). The logo sits inside it at 2.4 m height |
| Light architecture | Ceiling ring (radius 3.6 m, height 4.2 m, strip 0.08 m wide). A "light blade" (0.12 x 2.2 m) moves with the sweep. Floor guide ring (radius 3.0 m) draws on through a `_Progress` float in a tiny unlit strip shader (no per-frame mesh rebuilds) |
| Lights | (1) The sun is dimmed to about 0.2 and cooled. Restore its saved values afterwards. (2) **One sweep spot**: height 3.8 m, moving from z -3.2 to +3.2 and aimed down and toward the viewer's side. Angle 35° (inner 15°), range 7 m, no shadows, culling mask Showcase. Its cone must never contain the eye. Optional (3): a dim cool rim point behind the car |
| Ambient and reflection | Save and restore `RenderSettings` ambient values. A **baked 128 px studio cubemap** of the set is applied through a Custom `ReflectionProbe` (box over the stage, importance 2) that exists only during the reveal. No realtime probe [R18][R19] |
| Car "welcome lights" | The Jetta's lamp meshes were stripped (WorldBuilder.Jetta.cs:19). Add two small emissive DRL strip meshes and a tail strip parented to the car, fitted to the lamp positions. Verify the geometry. Also use them in the cockpit if wanted |

[I] Fallback if the layer swap is unwanted: copy the car's meshes at full scale onto the UI layer, as the current miniature does (IntroSequence.cs:114-130). Prefer the real car, so that the car seen from outside is literally the one the user sits in.

### 3.3 Timeline: first launch (worst case 21.2 s, typical about 17 s)

| Stage | t (s) | Beats |
|---|---|---|
| **S0 Boot** | 0.0-0.8 (up to 1.5 if tracking is late) | Fade quad at full black. Wait until the head pose is tracked, for 2 frames. Build the set, swap layers and set the lighting, all under black. `AlignHeadTo(showcaseEye, toward car centre)`. Low room tone starts |
| **S1 Brand** | 0.8-4.5 | Fade in from black over 0.8 s into a dim pavilion. The car is a **silhouette** against the backdrop gradient. 1.0-2.2: portal edge strips draw outward from the centre. 1.6-2.6: logo resolves inside the portal, with a soft brand swell. 2.4: title line. 2.0 onwards: the small "Enter vehicle" chip shows at 50% opacity |
| **S2 Reveal** | 4.5-11.0 | 4.5-5.5: floor ring draws under the car. 5.0-8.0: the **sweep spot and blade travel rear to front** (smoothstep easing, intensity 0 to 6 to 2), and the highlight runs along the shoulder line, with a subtle spatial whoosh moving with it. 8.2: the car's **welcome lights** ramp up over 0.6 s (DRL and tail), with a soft chime from the car. 8.5-10.5: the showroom fills, as the ceiling ring and ambient rise and the logo dims to 40% as stage signage. 10.0: caption appears |
| **S3 Enter** | 11.0 to user (at most 17.0) | The chip becomes the primary button, 1.1 m from the head, 20° below eye level and 15° to the right, so it doesn't cover the car. It is chosen with the laser or A/X/trigger. **Auto-continues after 6 s idle** (useful for operators) |
| **S4 Seat transition** | +1.7 s | 0.0-0.5: fade to black, eased. A door-open click plays from the driver's door position. 0.5-1.0: **black hold**. At 0.6, restore layers, sun, ambient, reflection and the culling mask, then destroy the set. At 0.7, call `Recenter()`, which puts the head at `eyeLocal + seatOffset` with yaw along the car. At 0.75, the door shuts (spatial) and the city bed drops to 20% with a cabin low-pass. 1.0-1.7: fade in from black over 0.7 s into the cockpit, with the city visible through the glass |
| **S5 Cockpit wake** | +2.5 s | 0.0: cluster backlight on (unlit materials 0 to 1 over 0.3 s). 0.2-1.4: **needle sweep** to maximum and back (`PatrolDashboard` override). 0.5: **engine start** one-shot (starter plus catch, about 1.2 s), a light haptic pulse when it catches, then the idle loop fades in (gated by a new `AmbientAudio.EngineRunning` flag). 1.2-2.5: city ambience returns to its normal level. 2.5: welcome panel plus the "welcome" voice, as now |

**Skip rules.** The current fresh-press logic stays, so a held trigger never skips (IntroSequence.cs:201-205).
- Press during S0: go straight to the seat behind the existing black, then S5 shortened to 1.2 s.
- Press during S1-S3: go to S4 at once.
- Press during S5: finish instantly (needles at rest, engine idling, full ambience, welcome panel).
- S4 is not skippable (1.7 s).
- Worst-case time from skip to the welcome panel: about 3.5 s.
- `SkipNow()` (used by 12 test suites) must apply the full end state synchronously.

**Shorter variants**
- **New User** (a new person): fade from the results panel. Then S1 for 1.5 s (logo only), S2 for 3.0 s (sweep 2 s, then the fill), S3 auto-continues at 3 s, S4 takes 1.7 s, and S5 takes 1.5 s (needle sweep only, no restart because the engine is already running). About 10-11 s, still skippable.
- **Restart and Exit to Menu**: unchanged (the existing blink). Adds **0 s**.
- [I] Optional setting: "Intro: Full / Short / Off" (PlayerPrefs), for test centres that relaunch often.

### 3.4 On-screen copy (3 lines maximum, all world-locked)
1. `TATWEER  ·  SMART DRIVING TEST`: the portal title. Cap height 0.30 m at about 11 m, roughly 1.6° [I].
2. `Your test car is ready.`: caption under the logo, appearing in S2.
3. `Enter vehicle   (A)`: the button. It doubles as the skip affordance from t = 2.0 s, so no separate "press any button to skip" text is needed.

Remove the feature cards and the progress bar. The welcome panel and the tutorial already explain the test.

### 3.5 Code touch-points (for the implementing engineer)
- **`IntroSequence`**: rewrite as a stage machine. Keep `Instance`, `Playing`, `Play(Action)`, `Skip()`, `SkipNow()` and `playOnStart`. Add a `Mode { Full, Short }` argument.
- **New `ShowroomStage`**: builds and tears down the set, layer swap, lighting snapshot and restore, and the reflection probe.
- **`ScreenFade`**: add `FadeOut(sec, onBlack)`, `FadeIn(sec)` and `IsBlack`. Keep `Blink` for emergency resets.
- **`DrivingSimulator`**: factor out `AlignHeadTo(worldEye, worldFwd)`, and make `Recenter()` call it with the seat target. Subscribe to `XRInputSubsystem.trackingOriginUpdated` (idempotent [R17]): during the reveal, re-align under a `Blink`; when seated, `Recenter()`. `NewUser` calls `Play(Short)`.
- **`PatrolDashboard.Wake()`**: the needle sweep. **`AmbientAudio`**: the `EngineRunning` gate and an ambience master fade. **`VehicleSounds`**: move the door-close to S4 (new door-open, engine-start, brand-swell, whoosh and chime clips, synthesised offline in `Tools/Audio/generate_vehicle_fx.py`).
- **Tests**: update `ImmersionTest` captures to `intro-1-brand` (about 2.6 s) and `intro-2-reveal` (about 7 s). Update its door assertion (ImmersionTest.cs:153), because the door now plays at the seat entry, not at `StartSession`.

### 3.6 Acceptance criteria
1. **No forced motion.** A per-frame log of the `head.parent` pose shows changes only on frames where the fade alpha is 1. The rotation delta is yaw only. Nothing except the fade quad is parented under `head`. The car's Rigidbody stays still (under 0.01 m/s).
2. **Head tracking.** The view responds to 6DoF head motion on every frame, from the first tracked frame to the end. Head-tracked graphics appear within 1.5 s of `Start` (inside the VRC 4 s limit [R6]).
3. **No flashes.** Mean frame luminance (head camera, 64 px readback at 10 Hz in the editor) never changes by more than 10% within 0.3 s, except during the scripted fades. No emissive element pulses faster than 1 Hz. The spot cone never contains the eye [R7][R8]. Fades: out at least 0.4 s, hold at least 0.3 s, in at least 0.5 s, all eased.
4. **Durations.** Full sequence 25 s or less in the worst case (auto-continue). New User 12 s or less. Restart adds 0 s. Any fresh press reaches the welcome panel within 3.5 s.
5. **End state** (normal, skip or `SkipNow`): head within 1 cm of the eye point and yaw within 2° of the car's forward direction. Car layers, culling mask, sun, ambient and reflection settings restored to their saved values (tested by comparison). Set destroyed. Engine running. State is Welcome with the panel visible.
6. **Quest 2 performance** (OVR Metrics at 72 Hz, 13.9 ms frame):
   - 0 stale frames during the sequence.
   - App GPU time 11 ms or less, CPU main thread 8 ms or less.
   - **0 B of garbage per frame** after the one-time build.
   - The build and restore hitches (≤50 ms each) happen only under black.
   - At most 2 realtime lights besides the sun, with no additional-light shadows.
   - No realtime reflection probes and no post-processing.
7. **Legibility.** Text cap height is at least 1.5°. The button is at least 0.06 m tall at about 1.1 m and can be reached by the laser from either hand.
8. **Regression.** All suites that call `SkipNow()` pass unchanged. ImmersionTest passes with the updated captures and door check.

## References
- [R1] Oculus Best Practices (2017 PDF mirror): https://www.cs.sjtu.edu.cn/~shengbin/course/vr/misc/oculus_bestpractices.pdf. Summary: https://www.engadget.com/2014-01-16-oculus-best-practices.html
- [R2] Meta, "Lessons from the Frontlines: Modern VR Design Patterns": https://developers.meta.com/horizon/blog/lessons-from-the-frontlines-modern-vr-design-patterns/
- [R3] Meta, Locomotion comfort and usability: https://developers.meta.com/horizon/design/locomotion-comfort-usability/
- [R4] Meta, Comfort design guidelines: https://developers.meta.com/horizon/design/comfort/
- [R5] Unity XRI Tunneling Vignette Controller: https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.4/manual/tunneling-vignette-controller.html
- [R6] Meta VRC.Quest.Performance.3: https://developers.meta.com/horizon/resources/vrc-quest-performance-3/
- [R7] WCAG 2.2, Three Flashes or Below Threshold: https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html
- [R8] Xbox Accessibility Guideline 118, Photosensitivity: https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/118
- [R9] Meta Growth Insights, new-user onboarding: https://developers.meta.com/horizon/blog/growth-insights-series-building-competency-new-user-onboarding/
- [R10] Unity Auto Showroom template (Volvo XC40): https://unity.com/blog/industry/take-a-ride-with-the-auto-showroom-sample-template-and-volvo-xc40-recharge
- [R11] Unity, "Rendering in the fast lane" (Lexus): https://blog.unity.com/cn/manufacturing/rendering-in-the-fast-lane-real-time-results-for-automotive. Lexus virtual production: https://unity.com/blog/lexus-opens-the-door-for-virtual-production-in-unity
- [R12] Demodern, Mazda pop-up VR: https://www.demodern.de/en/projects/mazda-popup-vr
- [R13] GT7 PS VR2 manual (VR Showroom): https://gran-turismo.com/gb/gt7/manual/psvr/01. GTPlanet: https://gtplanet.net/new-gran-turismo-7-psvr-2-video-shows-vr-showroom-and-deep-forest-gameplay
- [R14] Live Design, "Loadout: Roll Out": https://www.livedesignonline.com/staging-rental/loadout-roll-out. UVLD product reveals: https://www.livedesignonline.com/blog/uvld-supports-scion-event-toyota-dealer-meeting-lighting-and-media-servers-product-reveals
- [R15] Unity XROrigin.MoveCameraToWorldLocation: https://docs.unity3d.com/Packages/com.unity.xr.core-utils@2.3/api/Unity.XR.CoreUtils.XROrigin.MoveCameraToWorldLocation.html
- [R16] Unity XR Origin reference (tracking modes, Camera Y Offset): https://docs.unity3d.com/Packages/com.unity.xr.core-utils@2.3/manual/xr-origin-reference.html
- [R17] Unity issue, trackingOriginUpdated fires twice on recenter: https://issuetracker.unity3d.com/issues/event-xrinputsubsystem-dot-trackingoriginupdated-triggers-twice-when-recentering-the-view. API: https://docs.unity3d.com/ScriptReference/XR.XRInputSubsystem-trackingOriginUpdated.html
- [R18] Meta, Unity Forward+ rendering on Quest: https://developers.meta.com/horizon/documentation/unity/unity-forward-plus-rendering/
- [R19] Unity, Reflection probe performance: https://docs.unity.com/en-us/engine/6000.3/manual/lighting-overview/reflections/ref-probe-performance
- Context: ZeroLight VR configurator https://zerolight.com/solutions/vr-car-configurator. Meta Unity best practices https://developers.meta.com/horizon/documentation/unity/unity-best-practices-intro/
