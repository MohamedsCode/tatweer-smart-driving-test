# VR UI research, audit and redesign spec (Quest 2 driving test)

Scope: in-drive HUD, notifications, menus and intro for the TATWEER Smart Driving Test (Unity 6.3 URP, OpenXR, Quest 2, offline).
Status: research and spec only. No code was changed. Tags: **[V]** = verified in a source fetched for this doc (see References), **[I]** = my inference or design judgement.

---

## 1. Research findings (what the evidence says)

**Platform (Meta / Android XR)**
- Meta discourages traditional HUDs in immersive apps: a HUD's depth plane contradicts any scene element closer than it, and a reticle at the wrong depth shows as a double image. Fixated content should be at least 0.5 m away, and about 1 m is a comfortable distance for menus [V, Meta *Display*].
- "Avoid anchoring content statically in front of the user's camera". Give the user stable visual references to ground them during movement [V, Meta *Comfort*].
- Type: Inter is the recommended typeface. Heavier weights read better. No italics. 14 px is the floor and 18 px or more is comfortable on Meta panels. Test on hardware [V, Meta *Typography*]. Meta's px are panel units, not angles, so they can't be converted to a distance-independent size [I].
- Colour: 4.5:1 contrast for body text and 3:1 for large text and non-text UI. Use consistent semantics (green success, red error, yellow warning) and never colour alone. **Avoid #FFFFFF and #000000**: no darker than #1A1A1A on dark UI [V, Meta *Color*]. The Quest LCD can't separate levels below about 13/255, so author dark content brighter [V, Meta *Display*].
- Android XR: put primary content inside a **41° field of view**. 14 dp is the minimum type size, at a dp-to-dmm ratio of 0.868 (that is, 14 dp ≈ 12 dmm, or about 0.7° em). Use **sentence case** (it reads more easily than caps), short lines, normal or heavier weight, and limit text attached to moving objects [V, Android XR *Visual design*].
- dmm (distance-independent millimetre) is 1 mm at 1 m, so it is an angular unit [V, Android XR; Google VR sticker sheet]. One study suggests about 41 ± 14 dmm for comfortable reading [V, secondary, arXiv 2004.01545].
- Quest 2 is about **20 pixels per degree** (Quest 3 is 25) [V, Meta optics blog]. So a 0.5° cap height is only about 10 px tall. Thin strokes and small captions blur [I].

**Automotive HUD and cluster**
- NHTSA visual-manual guidelines: a single glance away from the road should be **≤ 2 s**, and a whole task **≤ 12 s** in total [V, NHTSA 2013]. Every in-drive element must be readable in one glance of well under 2 s, so a message must be glanceable, not readable [I].
- FHWA in-vehicle guidelines [V, FHWA-RD-98-057]:
  - Minimum symbol height: 30 arcmin for titles, 20 arcmin for critical or dynamic items, 16 arcmin for static items.
  - Urgent messages are "a single word or a short sentence". Text shown while moving is "no longer than 4 information units". Navigation instructions carry 3 to 4 units.
  - An auditory tone before a visual message raises compliance.
  - Colour meanings: red = stop/warning, yellow = caution, green = go/OK. Use at most 4 colours for casual users, and make critical colour coding redundant with shape.
  - The HUD image sits **2.35 to 2.8 m** from the eye.
  - Those arcmin floors assume high-PPD car displays. At Quest 2's 20 PPD they come out at 5 to 10 px, so this spec roughly doubles them [I].
- An aftermarket HUD note recommends a virtual image about 3° below the line of sight, at 2.4 m or more [V, TI DLPA073A]. ISO/TS 21957 defines HUD look-down angle and ISO 15008 defines cluster legibility, but neither text was accessible [V scope only].

**VR cockpit games**
- EA Motive (Star Wars: Squadrons VR) put radar, damage, ammo and speed into cockpit instruments. Their reason: UI "projected onto invisible planes inside the cockpit... could lead to severe eye strain" as focus shifts to distant targets. All non-diegetic UI had to fit inside the cockpit and "not intersect any of the geometry". Standard UI stayed available as an option [V, EA Motive].
- Research reports that contextual, event-driven information suits diegetic presentation and persistent information suits non-diegetic [V, VRCHI 2025]. Notification placement measurably changes how notifications are perceived [V, Rzayev et al. CHI PLAY 2019; per-condition results not verified].
- **What this means for a driving sim [I]:** the cockpit is the user's stable rest frame. UI locked to the car moves with that frame and reads as part of the vehicle. Head-relative UI, even lazy-follow, swims against the dashboard on every head turn and fights the cockpit's depth cues.

---

## 2. Audit of the current UI

All sizes are world metres. `UiKit.Label(height)` takes the **cap height** (UiKit.cs:241, 300). Angles are cap height divided by distance.

### 2.1 Inventory

| # | Element | Source | Size / placement | Timing | Problems |
|---|---|---|---|---|---|
| 1 | Speed-limit roundel | VRHud.cs:53-59, 41 | Disc r .062 (≈4.9° diameter) at 1.45 m, head-follow at (-24°, +15°) | Always on while driving | Sits on the A-pillar in every capture: drawn at 1.45 m with ZTest Always over a pillar about 0.5 m away, which is a depth conflict. On overspeed it gets a pulsing halo and a scale throb (VRHud.cs:411-417), a "SLOW DOWN" caption (.016 m, 0.63°), a "Slow down" toast (SpeedWarningController.cs:41) and amber/red digital speed on the cluster (PatrolDashboard.cs:81). That is **four channels for one fact**. |
| 2 | HUD traffic-light icon | VRHud.cs:234-294 | Housing .05×.126 at (-14.5°, +15°), with glow discs | Within 90 m of a signal | Duplicates the real signal head that stands right beside it (`immersion/hud-traffic-light.png`). In a *driving test* this teaches users to read the HUD instead of the road. |
| 3 | Navigation card | VRHud.cs:62-73, 304-332 | Rounded panel .34×.13 (r .024) at (+23°, +15°). Contents: icon, distance .031, action .0185, hint .014 in blue bold (0.55°), "2 / 5" .0135 (0.53°), 5 dots | Live, 5 Hz | Five levels of hierarchy in 13 cm. Hint and step text are below legibility. Progress is shown twice (dots plus "n / 5"). Between steps the card is **empty except "3/5"** (`uxpass/hud.png`, `immersion/hud-warning-long.png`). It overlaps the headliner and mirror area. |
| 4 | Warning / info toast | VRHud.cs:76-80, 139-181, 420-432 | Panel up to .56 wide, wraps to 3 lines, r .022, with a coloured bar. Head-follow at (0°, +11°), text .022 (0.87°) | 2.5 to 6 s, **scaled by word count** (VRHud.cs:137) | Centred over the top of the road view: it covers signal heads in `hud-warning-long.png`. Word-count timing rewards long copy. A pre-empted message is **re-queued and shown again later** (VRHud.cs:157-159), so stale warnings reappear. Five tones (VRHud.cs:6), and Low (.36,.78,.96) is indistinguishable from Info/Accent (#009BDE). |
| 5 | HUD anchoring | VRHud.cs:202-221 | Lazy follow at 14/s (about 70 ms) | — | Functionally head-locked, which goes against Meta's comfort and HUD guidance. The header comment (VRHud.cs:8-11, "no smoothing") contradicts the code. |
| 6 | Menu panel chrome | VRMenu.cs:240-261 | Drop shadow (+3 cm, 35% black), edge, r .04 panel, accent bar, logo and "SMART DRIVING TEST" footer on secondary panels | — | The template look: shadow, glow-edge, pill buttons (r = h/2, VRMenu.cs:286-287) and a brand footer repeated on Pause, Settings and Results. The panel at 1.25 m is drawn over the steering wheel and cluster (`welcome-after-intro.png`), another depth conflict. |
| 7 | Welcome | VRMenu.cs:48-60 | Logo, title in caps with tracking +16, a sentence at .017, 3 buttons | — | The sentence has a double space and runs to 13 words. Brand appears twice (logo wordmark plus title). |
| 8 | Ready card | VRMenu.cs:63-72 | Title .036, body .0165 with inline `<b>` | — | Two control instructions crammed into one sentence (`immersion/ready.png`). |
| 9 | Settings | VRMenu.cs:75-93 | Credits text at .0105 (0.48°) | — | Credits are illegible on Quest 2. That's fine for a licence notice, but put it on its own page. |
| 10 | Results | VRMenu.cs:115-164 | Ring, pill badge with overshoot (VRMenu.cs:203), 5 rows, feedback line, amber rules summary .0135 | Animated reveal | Reason strings are full sentences with the reaction time appended (InstructionManager.cs:93, 251-253), so they **wrap and overlap the next row** (`ui/07-results-unsuccessful.png` rows 3-4). Rows touch the panel edge. |
| 11 | Intro | IntroSequence.cs:54-155 | 9 s. Gradient dome, 70 twinkling motes, horizon sweep, pulsing logo glow, title tracking animated 40→18, turntable car with a glowing ring and 2 lights, **4 ALL-CAPS feature cards** with marketing copy, progress bar, skip hint | 9 s | Reads as a stock "product launch" template. Dome colours of 2 to 8/255 (IntroSequence.cs:299) sit below the LCD's 13/255 floor, so expect banding and crushed blacks. The header comment still says "Patrol" but the car is the Jetta. |
| 12 | Tutorial | ControllerTutorial.cs:103-105, 190-292 | Title .036, body .021, status .024 | — | Mostly good. "Nice steering!" and the `<b>` markup are the only tone issues. |
| 13 | Gear / reset / contact info | DrivingSimulator.cs:290, 395, 406 | Toast | 2.5 to 3 s | "Reverse gear: right trigger backs up, left trigger brakes." (9 words) repeats the tutorial. The cluster already shows the gear (PatrolDashboard.cs:82). |

### 2.2 System-level issues
- **Font**: `UiKit.Font` loads `Resources/UI/UIFont` (UiKit.cs:91), and **no such asset exists** in the project. Every label falls back to TMP's default **Liberation Sans** (an Arial clone). This is the single biggest "generic" tell.
- **Palette**: the panel is #0B121C at 94% (UiKit.cs:13), darker than Meta's #1A1A1A floor and the LCD floor. Text is about #F2F5FA, close to pure white. The HUD uses 6 hues at once (red, amber, green, two blues, grey).
- **Depth**: `Tatweer/UIOverlay` uses ZTest Always (UIOverlay.shader). That's fine in clear air, but every HUD element that overlaps nearer cockpit geometry (A-pillar, mirror, wheel) becomes a stereo conflict.
- **Priority logic is split across three places**:
  - `InstructorWarningManager.Warn` has per-id cooldowns only (InstructorWarningManager.cs:63-76). It has no group or global rate limit, and `queue`, `voice` and `queueTimeout` are dead fields (lines 21-29).
  - `VRHud.ShowWarningCore` re-queues pre-empted messages.
  - `InstructionManager.Resolve` posts an outcome toast in the same frame as the rule alert. EdgeCaseTest.cs:175-176 shows this "outcome then red-light alert" double.
- **Copy**: lowercase sentence fragments with a "Missed: " prefix (InstructionManager.cs:141), and the same reason sentence is reused for the toast and the results row.

---

## 3. Design language

### 3.1 Placement zones (car frame; angles from the default eye point; yaw + = right, pitch + = up)

| Zone | Where | Distance / anchoring | Content |
|---|---|---|---|
| **Z0 Road-clear** | yaw ±14°, pitch −3° to +9° (road, signals, signs) | — | **Nothing, ever**, including menus while driving. |
| **Z1 HUD strip** | Centre yaw 0, pitch −4.5° (band −3° to −6°). The bottom edge must sit ≥ 0.5° above the dash-top line as seen from the eye, so no cockpit geometry is in front of it. | **2.5 m**, car-locked (child of the vehicle, *not* the head), facing the eye point | One alert chip (centre). Tune the pitch on device: the screenshots put the dash top at about −6° [I]. |
| **Z2 Nav chip** | yaw +9°, pitch −4.5° (right end of Z1, below the rear-view mirror) | 2.5 m, car-locked | Turn arrow, distance, action of ≤ 3 words |
| **Z3 Cluster (diegetic)** | The real instrument display behind the wheel (pitch about −13°) | On the dashboard surface, **depth-tested** (normal ZTest) so the wheel and hands occlude it | Live speed and gear (already there), **speed-limit roundel**, 5-segment step progress |
| **Z4 Menu** | Centre pitch +3°, lower edge ≥ −3° | 1.25 m at open time, then world-fixed (as now) | Welcome, pause, settings, results |
| **Z5 Look-away pip** (P0 only) | Head-relative, pitch −14°, yaw 0 | 1.4 m | Shown only while head yaw is > 35° off car-forward (mirror check, side window). Icon only, red. |

Rules:
- Remove head-follow from the driving HUD entirely. Car-locked UI moves with the cockpit, the frame the user perceives as stable [V Meta Comfort + I].
- Remove the HUD traffic light. The test must make users read real signals.
- Move the speed limit to the cluster, next to the digital speed, which already turns amber/red (PatrolDashboard.cs:81). `PatrolDashboard.limitRoundel` and `speedLimit` already exist.

### 3.2 Type (Inter, OFL; TMP SDF 1024² atlas, Latin plus digits plus `·–→°`, padding 9)

Set sizes in **degrees of cap height**. Metres = tan(deg) × distance. The `UiKit.Label` height values below are for 2.5 m (HUD) and 1.25 m (menu).

| Token | Cap height | HUD 2.5 m | Menu 1.25 m | Weight | Use |
|---|---|---|---|---|---|
| `type.display` | 1.30° | .057 | .028 | SemiBold, tabular figures | Nav distance, results score |
| `type.title` | 1.00° | .044 | .022 | SemiBold | Alert text, panel titles |
| `type.body` | 0.80° | .035 | .0175 | Regular | Menu body, nav action |
| `type.caption` | 0.62° | .027 | .0135 | Medium | Secondary labels. **Hard floor. Nothing smaller in-drive.** |
| `type.legal` | 0.50° | — | .011 | Regular | Credits page only |

- Sentence case everywhere. Retire the +16 tracked caps titles. One optional eyebrow (`caption`, caps, +6 tracking) per menu panel at most.
- Line length ≤ 40 characters in menus and **one line in-drive**. No `<b>` mid-sentence. No italics [V].
- Tabular figures for numbers that update (distance, speed) so they don't jitter.

### 3.3 Colour tokens (sRGB; contrasts measured against `surface.hud`)

| Token | Hex | Use |
|---|---|---|
| `surface.hud` | #1C2128 @ 78% | HUD chips (enough to separate from sky, still lets the world through) |
| `surface.menu` | #1C2128 @ 96% | Menu panels. No shadow, no glow edge. |
| `surface.raised` | #262C35 | Secondary buttons, results rows |
| `stroke.subtle` | #FFFFFF @ 10%, 1.5 mm | Optional hairline on menu panels only |
| `text.primary` | #E6EAF0 (≈13:1) | All primary text |
| `text.secondary` | #A7B0BC (≈7:1) | Labels, units |
| `accent` | #009BDE brand (≈5.2:1) | Primary button, focus ring, active nav arrow. **Never** used for status. |
| `status.critical` | #FF4D3D (≈4.9:1) | P0, failed step |
| `status.caution` | #FFB020 (≈8.8:1) | P1/P2, overspeed level 1 |
| `status.ok` | #3DD68C (≈8.6:1) | Passed step, P3 success |

- In-drive, colour goes only on the **icon and a 3 mm leading keyline**. Chip fills stay neutral and text stays `text.primary`. Status is always redundant with shape: octagon = stop, triangle = caution, circle = regulatory [V FHWA].
- No more than 2 status hues visible at once in-drive. Drop `HudTone.Low` and `HudTone.Info` (both blue) and use neutral.

### 3.4 Spacing, radius, icons
- **Spacing**: 4-step scale in degrees: 0.25 / 0.5 / 1.0 / 2.0. HUD chip padding is 0.5° horizontal and 0.35° vertical. Gap between icon and text is 0.35°.
- **Radius**: ≤ 20% of element height and never a pill, except toggles. HUD chip at 1.9° tall gets r 0.3° (about 13 mm at 2.5 m). Menu panel gets r 16 mm (not 40). Buttons get r 10 mm. Nested radius = outer − padding.
- **No** drop shadows, glows, halos, gradients or animated tracking. Delete: logo glow, turntable glow and ring, motes, overspeed halo, signal glows, menu "Shadow" mesh.
- **Icons**: flat, single-colour, geometric meshes (keep the `IconPoly` approach). Consistent stroke of about 0.12° at 2.5 m. Icon box is 1.2° in-drive. The set is limited to: arrows (straight, left, right, U-turn), stop octagon, give-way pedestrian, caution triangle, collision (two converging chevrons), tick, cross. No emoji and no font glyphs (✔ ✘ in InstructionManager.cs:366 aren't in the font).

### 3.5 Motion
- **Enter**: opacity 0→1 in 160 ms, ease-out cubic, plus a 0.15° upward settle. P0 enters in 90 ms with no settle. **Exit**: 220 ms, ease-in. **Replace**: crossfade 120 ms in place, with no slide.
- No scale animation in-drive (it reads as zooming in the periphery). No continuous pulsing. Overspeed is a steady colour change. P0 may blink its icon **twice** at onset (2 × 250 ms), then hold steady.
- Menus: fade plus 0.98→1 scale in 200 ms. Delete the badge overshoot and keep the row reveal stagger at ≤ 60 ms per row.
- All in-drive UI is car-locked, so it never moves relative to the cockpit.

---

## 4. Notification architecture

**Channels.**
- The nav chip (Z2) and cluster (Z3) are **persistent state** and are not in the queue.
- The alert chip (Z1) is the **only transient slot**, so at most one notification is visible.
- Voice is reserved for instructions (unchanged).
- Sound: P0 plays the existing `PlayAlertSound`, P1 a single soft tick, P2 and P3 are silent. Success gets a haptic pulse.

| Tier | Meaning | Colour | Min / max on screen | Behaviour |
|---|---|---|---|---|
| **P0 Critical** | Act now: imminent harm | critical | 2.0 s / held while the condition persists (max 6 s) | Pre-empts anything instantly. Also shows the Z5 pip if looking away. Plays the chime. |
| **P1 Caution** | Act now: corrective | caution | 2.0 s / 3 s | Pre-empts P2 and P3. Never pre-empts P0. |
| *(Instruction)* | Active instruction | accent | persistent | Lives in the nav chip. When a new step starts, the chip gets one 300 ms emphasis, and P2/P3 are **deferred while the instruction voice is playing** (drop them if still waiting after 2 s). |
| **P2 Feedback** | A violation already happened | critical (serious) or caution | 2.2 s fixed | Waits for the slot. At most **1 queued** and it expires after 1.5 s. Never re-shown after pre-emption. |
| **P3 Progress** | Good outcome / state change | ok or neutral | 1.6 s | Dropped (not queued) if any P0–P2 was visible in the last 2 s. |

**Rules** (one `HudNotifier` owns all of them; `InstructorWarningManager.Warn` and `VRHud.ShowWarning` become thin forwards):
1. **Data**: `NotificationDef { key, group, tier, copy, icon, cooldown }` in one static table (copy in one place, localisation-ready). Callers post a key, not a sentence.
2. **Dedup**: if the same key is visible, extend the timer and don't re-animate. If the same `group` is visible (for example `lane.*`, `speed.*`, `redlight.*`), replace the text in place.
3. **Cooldowns**:
   - Per key: keep the existing values.
   - Per group: lane 10 s, speed 12 s, observation 20 s, pedestrian 6 s.
   - Global: ≥ 4 s between two P2s.
4. **Event merge**: an instruction outcome and a rule alert from the same event show **one** message. If a P0/P2 alert explained the cause within 3 s, the step result only updates the cluster progress segment (red), with no toast.
5. **Duration comes from tier, not word count.** Delete `ReadingSeconds` (VRHud.cs:137). Copy is ≤ 3 words, so ≤ 4 information units [V FHWA].
6. **Suppress** while paused or a menu is open, during the first 2 s after a step starts, and for any "…ahead" notice the nav chip already shows (generalise `CoveredByInstruction`).
7. **Pre-emption** discards P2/P3 (no re-queue of stale messages, unlike VRHud.cs:157-159).

---

## 5. Copy rewrite

Tone: imperative, calm, no "you", no "please", no punctuation except "·". Icon: Y/N. Duration: from the tier table.

| Key / source | Current | Proposed | Tier | Icon |
|---|---|---|---|---|
| collision (DrivingSimulator.cs:411) | Collision. Keep your distance | **Collision** | P0 | Y collision |
| ped_contact (PedestrianCrossingController.cs:283) | Pedestrian hit | **Pedestrian struck** | P0 | Y pedestrian |
| ped_giveway (:253) | Give way to pedestrians | **Give way** | P0 | Y pedestrian |
| tl_red_stop (IntersectionSignalCoordinator.cs:321) | Red light. Stop | **Stop · red light** | P0 | Y octagon |
| lane_side (LaneDisciplineMonitor.cs:40) | Wrong side of the road | **Keep right** | P0 | Y caution |
| blind_spot (ObservationMonitor.cs:154) | Car in your blind spot | **Blind spot** (plus a side chevron) | P0 | Y caution |
| speed_l2 (SpeedWarningController.cs:47) | Too fast. Limit {n} km/h | **Slow down** (the limit is on the cluster, which turns red) | P1 | Y circle |
| speed_l1 (:41) | Slow down | *No toast.* Cluster speed turns amber. | — | — |
| ped_slow (:252) | Slow down for pedestrians | **Slow · crossing** | P1 | Y pedestrian |
| stop_complete (StopSignController.cs:36) | Come to a full stop | **Stop fully** | P1 | Y octagon |
| lane_stay (LaneDisciplineMonitor.cs:56, 100) | Stay in your lane | **Stay in lane** | P2 caution | N |
| lane_solid (:82) | Don't cross the solid line | **Solid line crossed** | P2 caution | N |
| lane_indicate (:87) | Use your indicator | **Indicate first** | P2 caution | N |
| tailgate (ObservationMonitor.cs:145) | Keep a 2-second gap | **Too close · 2 s gap** | P2 caution | N |
| mirror_check (:89) | Check your mirrors | **Check mirrors** | P2 caution | N |
| lane_mirror (:159) | Check your mirror before changing lanes | **Mirror first** | P2 caution | N |
| tl_red_violation (IntersectionSignalCoordinator.cs:331) | You ran a red light | **Red light run** | P2 critical | Y cross |
| tl_amber (:336) | You ran an amber light | **Amber light run** | P2 caution | N |
| ped_failyield (PedestrianCrossingController.cs:268) | You didn't give way | **Didn't give way** | P2 critical | Y cross |
| stop_violation (StopSignController.cs:50) | Missed the stop sign | **Stop sign missed** | P2 critical | Y cross |
| Step failed: time (InstructionManager.cs:187→141) | Missed: time ran out for this instruction. | **Step timed out** | P2 caution | N |
| Step failed: other causes (:141) | Missed: the car did not stop completely… | Merged with the rule alert (rule 4). Otherwise **Step missed**. | P2 | N |
| Step success (:141) | You turned right at the junction. | *No toast.* Cluster segment turns green, plus haptic. | — | — |
| stop_good (StopSignController.cs:37) | Good stop | **Good stop** | P3 ok | N |
| ped thanks (PedestrianCrossingController.cs:259) | Thanks for giving way | *Delete* (covered by step success) | — | — |
| Rerouted back (InstructionManager.cs:295) | Back on route | **Back on route** | P3 | N |
| Teleport to route (:334) | Car moved back to the route | **Returned to route** | P3 | N |
| Reset (DrivingSimulator.cs:290) | Car reset to the road | **Car reset** | P3 | N |
| Minor contact (:406) | Minor contact. No penalty | **Light contact · no penalty** | P3 | N |
| Gear (:395) | Reverse gear: right trigger backs up, left trigger brakes. / Drive gear. | *No toast.* The cluster gear letter shows R/D. The first time in R, show P3 **Right trigger reverses**. | P3 | N |
| tl_ahead, tl_wait_green, stop_ahead, ped_ahead | (already suppressed during instructions) | *Delete.* The nav chip and the real signs carry this. | — | — |

**Nav chip copy** (NavigationGuide.cs:34-82): `Turn right` · `Turn left` · `Straight on` · `Stop, then left` / `Stop, then right` · `Give way` · `Pull in right` (destination) · `Go when clear` · `Stop at red` · `Prepare to stop` · `Move up to line` · `Wait for green` · `Arrived`. The lane hint becomes a lane glyph (two short bars, one lit) instead of the blue text "Keep to the right lane". "Re-routing" becomes a caution-coloured arrow plus `Rerouting`. Delete the "2 / 5" and dots from the chip, since progress moves to the cluster. **Hide the chip entirely between steps** (fixes the empty-card bug).

**Results rows**: title from the route (`Turn right at the junction`) plus a reason of ≤ 5 words **only on failures** (`Didn't stop fully`, `Timed out`, `Didn't give way · 1.6 s`). Successes show the tick only. Replace the badge pill with the word `Passed` / `Not passed` in `type.title`, status colour, next to the score. Turn the amber rules line into a `caption` row: `Road rules · 2 minor`.

---

## 6. Intro and menu redesign

**Intro (6 s, skippable)**: delete the motes, horizon sweep, logo glow, tracking animation, turntable glow and ring, point lights, feature cards and progress bar. Background is a static vertical gradient #12161C → #1C232C (≥ 13/255; no banding).
1. **0.0–2.0 s**: logo alone, 0.45 m wide at 2.6 m (≈10°), fades in over 600 ms.
2. **2.0–4.6 s**: the logo moves up 0.12 m. The title fades in below it: `Smart Driving Test` (`type.display` at 2.6 m = .059 m, SemiBold, tracking +1, sentence/title case). One line under it in `text.secondary` `type.body`: **`Five instructions · Pass with four`**. Optional: the Jetta, static, ¾ view, small (≈8°), no ring.
3. **4.6–6.0 s**: everything fades out (600 ms) into the cockpit.
- The skip hint `Press any button to skip` (`caption`, `text.secondary` at 60%) appears at 1 s, at pitch −12°.

**Welcome**: small logo top-left (no repeated wordmark), title `Smart Driving Test`, one line `Five instructions · Pass with four`, primary `Start`, and two quiet text buttons `Tutorial` · `Settings`. **Ready**: title `Ready`, two key-cap rows (`B  Pause`, `Hold right stick  Recenter`), button `Start`. **Pause**: title `Paused`, `Resume` (primary), `Restart`, `Settings`, `Exit`. No footer. **Settings**: move credits to an `About` sub-page at `type.legal` or larger.

---

## 7. Implementation notes (TMP plus simple meshes, no new packages)
- **Font**: add Inter (OFL) Regular, Medium and SemiBold as `Assets/Driving/Resources/UI/UIFont.asset` (the path `UiKit.Font` already loads), with a static atlas. Add `UIFont SemiBold` as a TMP weight entry so `FontStyles.Bold` maps to SemiBold, not faux bold.
- **Tokens**: add a `UiKit.Type` struct (deg values) with `UiKit.Cap(deg, dist) => Mathf.Tan(deg*Deg2Rad)*dist`. Replace the colour constants with §3.3, and alias `High` → `Critical` and `Medium` → `Caution` for a smooth migration.
- **HUD**: re-parent `VRHud.root` to the vehicle (not `head.parent`), then delete `FollowHead`, `BuildSignal`/`UpdateSignal`, `limitHalo` and the caption. Move the speed limit to `PatrolDashboard.limitRoundel` (rendered with a depth-tested material, not `UIOverlay`).
- **HudNotifier**: about 150 lines inside VRHud. It owns the single chip, the def table, cooldowns and the merge rule. `InstructorWarningManager.Warn(id, …)` forwards the `id`. `InstructionManager.Resolve` calls `HudNotifier.StepResolved(index, success, causeKey)`.
- **Budget**: in-drive is ≤ 2 chips plus the cluster labels, about 8 draw calls with one TMP material and one panel material. The intro drops roughly 70 mote renderers and 2 dynamic lights.
- **Verify on device** (Quest 2): Z1 pitch against the dash line, the 0.62° caption floor, and chip opacity over a bright sky. `ImmersionTest.cs:87-89` should capture the new chip, and it should use the new short copy.

---

## References
- Meta, Display (depth cues, HUD discouraged, 0.5 m / 1 m, LCD 13/255): https://developers.meta.com/vr/llmstxt/design/display.md
- Meta, Comfort: https://developers.meta.com/horizon/design/comfort/ · https://developers.meta.com/vr/llmstxt/design/comfort.md
- Meta, Typography (Inter, 14/18 px, no italics): https://developers.meta.com/horizon/design/styles_typography/
- Meta, Color (contrast, semantic colours, #1A1A1A floor): https://developers.meta.com/horizon/design/styles_color/
- Meta, Locomotion best practices (vignettes, acceleration): https://developers.meta.com/vr/llmstxt/design/locomotion-best-practices.md
- Meta, Infinite Display / PPD primer (Quest 2 ≈ 20 PPD): https://www.meta.com/blog/vr-display-optics-pancake-lenses-ppd/
- Android XR, Visual design (dmm, 0.868 dp→dmm, 41° FOV, 14 dp, sentence case): https://developer.android.com/design/ui/xr/guides/visual-design
- Google VR sticker sheet (dmm): https://developers.google.com/vr/design/sticker-sheet
- Text size study citing 41 ± 14 dmm: https://arxiv.org/pdf/2004.01545
- Unity XRI UI setup (world-space canvas, Tracked Device Graphic Raycaster): https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.0/manual/ui-setup.html
- NHTSA Visual-Manual Driver Distraction Guidelines (2 s / 12 s): https://www.nhtsa.gov/document/visual-manual-nhtsa-driver-distraction-guidelines-vehicle-electronic-devices-0 · https://www.govinfo.gov/link/fr/78/24861
- NHTSA DOT HS 812 360, Human Factors Design Guidance for DVIs (warning stages; not fetched, 403): https://www.nhtsa.gov/sites/nhtsa.gov/files/documents/812360_humanfactorsdesignguidance.pdf
- FHWA-RD-98-057, symbol height (30/20/16 arcmin): https://www.fhwa.dot.gov/publications/research/safety/98057/ch03.cfm
- FHWA-RD-98-057, colour coding: https://www.fhwa.dot.gov/publications/research/safety/98057/ch03a.cfm
- FHWA-RD-98-057, HUD distance, message length, alert tones: https://www.fhwa.dot.gov/publications/research/safety/98057/ch03b.cfm
- TI DLPA073A, HUD virtual image distance and 3° down angle: https://www.ti.com/document-viewer/lit/html/DLPA073A/virtual-image-distance-dlpa0731022
- ISO/TS 21957 (HUD visibility; scope only): https://standards.iteh.ai/catalog/standards/iso/34fa2f04-fee3-48bc-a30b-2afd4b52b6e6/iso-ts-21957
- ISO 15008:2017 (in-vehicle display legibility; scope only): https://www.iso.org/standard/62784.html
- EA Motive, The Making of VR, Star Wars: Squadrons (diegetic cockpit, eye strain, no geometry intersection): https://www.ea.com/studios/motive/news/the-making-of-vr-part-1
- UploadVR, Squadrons HUD modes: https://www.uploadvr.com/star-wars-squadrons-hud/
- VRCHI 2025, diegetic vs non-diegetic VR UI: https://doras.dcu.ie/32086/1/VRCHI2025-CameraReady-v1.pdf
- Rzayev et al., Notification in VR (CHI PLAY 2019): https://visvar.github.io/pub/rzayev2019notification.html
