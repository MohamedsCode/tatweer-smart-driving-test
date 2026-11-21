# Research summary: how the findings shaped the build

Full research with sources: [VR_UI_RESEARCH.md](VR_UI_RESEARCH.md) (UI/UX) and [VR_INTRO_RESEARCH.md](VR_INTRO_RESEARCH.md) (opening and seat transition). Baseline audit: [../Audit/BASELINE_AUDIT.md](../Audit/BASELINE_AUDIT.md).

## UI and notifications

| Finding (source) | What changed in the project |
|---|---|
| Meta *Typography*: use Inter, prefer heavier weights. The UI font asset was missing, so every label fell back to Liberation Sans. | Inter Medium (SIL OFL 1.1) is baked into a static 1024 SDF atlas at `Resources/UI/UIFont.asset` (op `qa-ui-install`). The licence is at `Assets/Driving/UI/Fonts/Inter/OFL-LICENSE.txt`. |
| Meta *Display* / *Comfort*: avoid HUDs anchored to the head, and avoid a HUD drawn in front of nearer geometry. EA Motive (Squadrons): keep UI inside the cockpit frame. | The HUD is now a child of the car. Chips sit 2.5 m out, on a strip just above the dash line, and the road band stays clear. Lazy head-follow is removed. The speed limit and step progress moved onto the real instrument cluster, depth-tested. |
| NHTSA 2 s glance and FHWA "single word or short sentence": at most 4 information units. | The copy table cuts every alert to 3 words or fewer ("Collision", "Keep right", "Slow down", "Red light run"). Duration comes from the tier, not from word count. |
| FHWA colour coding, made redundant with shape. Meta *Color*: no pure black or white, 4.5:1 contrast. | Tokens: #1C2128 graphite surfaces, #E6EAF0 text, status colours only on icons and keylines, brand blue only on actions. Icons are an octagon, triangle, circle, cross, tick, pedestrian and collision. |
| Attention management: one channel per event. | `VRHud` notifier: a single alert slot with tiers (critical > caution > feedback > progress), dedup per key, group cooldowns (lane 10 s, speed 12 s, observation 20 s, pedestrian 6 s), at least 4 s between feedback messages, at most one queued message (1.5 s expiry), and no re-showing of pre-empted messages. A step failure already explained by an alert adds no second message. |
| Android XR: sentence case, short lines. | Menus use sentence case with no tracked caps, no drop shadows, glows or pill buttons, and no repeated brand footer. Results rows give a reason of 5 words or fewer, only for failures. Panels are 20% larger (user request). |
| Removing the HUD copy of the traffic light. | The test should make drivers read the real signals. The HUD no longer draws one; the state is still tracked for rules and tests. |

## Opening and seat entry

| Finding (source) | What changed |
|---|---|
| Oculus Best Practices and Meta's design-patterns blog: never animate the camera; cut through black for viewpoint changes. | The camera is never animated. The rig moves only while the screen is fully black (`ScreenFade.IsBlack`), by yaw and translation only (`DrivingSimulator.AlignHead`). |
| Automotive reveal practice (Unity Auto Showroom, live reveal lighting): move the light, not the car. A turntable reads as a toy. | The real car stays parked. A dark pavilion is built from primitives. A single spot light sweeps rear to front along the body, a floor ring draws on, and the space fills with light. The portal frame holds the logo and title. |
| VRC.Quest.Performance.3 (head-tracked within 4 s), WCAG 2.3.1 (flashes). | Black boot of about 0.3 s, then a 0.8 s fade-in. No flashes; one blink in the whole sequence. |
| Meta Forward+ / probe cost notes. | One extra light, with no shadows and no realtime reflection probe. During the reveal the camera renders only the UI and Showcase layers, so the city is culled. |
| Onboarding: teach nothing in the intro. | At most three short lines: "Smart Driving Test", "Your test car is ready.", "Enter vehicle (A)". Skipping always goes through the same blink. |

Verified versus inferred: both research files tag each claim [V] or [I]. Fade timings, HUD pitch and type sizes are design judgements that need tuning on a Quest 2 headset. No headset was available during this work.
