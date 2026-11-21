# QA report: integrated production candidate

Scope: the full experience after the environment, driving-feel, Quest performance, UI/UX and intro work (commits `1a443e0` … `6cdaf4e`). Platform under test: Unity 6000.3.28f1 editor, play mode, on a Windows PC. **No Quest headset was connected**, so nothing below is a headset measurement unless stated.

## 1. Automated coverage (all suites run through the file job runner in play mode)

| Suite | Checks | Result (latest) | What it covers |
|---|---|---|---|
| Edge cases | 13 | 13/13 | Restart while braking / mid-instruction / during a signal change, pause with held inputs, A+B together, both steering methods, timeout path, results honesty, one-message-per-event HUD rule |
| Vehicle physics | 20 | 20/20 | Launch / top speed / braking / coasting, wall, angled and offset impacts, kerb climb, full lock, braking in a turn, repeated collisions, restart, **driving feel** (no squeal or thumps when cruising normally, squeal on an emergency stop, rumble strip, kerb thump) |
| Controls + tutorial | 20 | 20/20 | Triggers, thumbstick and grabbed-wheel steering, indicators, gear, pause, recenter, the tutorial flow |
| Immersion | 17 | 17/17 | Intro (plays, car parked, skip → welcome), HUD captures, signal state tracking, **merged signal lamps follow the controller**, mirrors' adaptive refresh, vehicle sounds, audio routing, AI traffic, **living city** (walkers on the footway, flags, fountains), **driving feel** wiring, UI pulse |
| Observation | 6 | 6/6 | Mirror checks, blind spot, tailgating |
| Navigation | 4 | 4/4 | Distance countdown, lane hint, re-routing, fallback reposition |
| Road-rules self-test | 28 | 28/28 | Signals, stop signs, speed limits, lanes, crossings, red-light and pedestrian logic |
| AI safety | 25 | 25/25 | AI cars at signals, gaps, crossings, the player car |
| Session flow | 18 | 18/18 | Launch → intro → start → five instructions; 5/5 success, 4/5 success (red light run), 3/5 unsuccessful; restart cleanup; New User; pause / resume; signal phase safety across 23k frames; red-light waits ≤ 5 s |

Total: **151 checks, all passing on the latest run of each suite.** The scoring rule (≥ 4 of 5 instructions = pass) is verified by the session runs.

## 2. Bugs found and fixed in this round

| # | Severity | Issue | Root cause | Fix | Verified by |
|---|---|---|---|---|---|
| 1 | High | Every UI label rendered in a fallback Arial-like font | `Resources/UI/UIFont` did not exist | Inter Medium SDF atlas installed (`qa-ui-install`) | Captures; immersion |
| 2 | High | HUD drawn over the A-pillar and headliner (depth conflict), head-locked | Head-follow overlay at 1.45 m with no depth test | Car-locked strip at 2.5 m above the dash line; cluster items depth-tested | Captures `hud-*.png` |
| 3 | High | Results rows overlapped; feedback copy stitched from titles | Full-sentence reasons wrapped onto two lines | Short reasons on failures only, single-line rows, rewritten feedback | `ui/05-07-results*.png`; session 18/18 |
| 4 | Medium | Stale warnings re-appeared later; an outcome and an alert doubled up for the same event | Pre-empted messages were re-queued | Notifier with tiers, dedup, cooldowns and merge rule | Edge case "Two alerts in one frame" |
| 5 | Medium | Nav chip visible behind the pause menu | HUD visibility ignored the pause state | Chips show only while driving and unpaused | Pause capture |
| 6 | Medium | Signal lenses hidden or misaligned on 52 heads; visor plates cut through the hoods | Housings left 3–4 cm off their heads by earlier widening; the lens sat behind the housing face | Heads re-aligned to housings, lens moved forward, old visors removed, hoods added | Signal captures; immersion lamp check |
| 7 | Medium | Echo (reverb) probe never fired | Raycast mask excluded the Default layer, which the city also uses | Mask fixed and limited to building-sized colliders | Physics feel check (echo 0.08 on the boulevard) |
| 8 | Low | Intro rebuilt a mesh and allocated garbage every frame; 70 mote renderers | Old intro design | Intro rewritten (no per-frame allocations except colour updates) | Code review |
| 9 | Low | TMP warning: ellipsis glyph missing | The row label used Ellipsis overflow | Truncate overflow | Log |

## 3. Known issues and limitations

- **Session test harness:** two of four runs stalled at the pause step while the editor was **unfocused** (the editor-side frame pump stopped stepping). The cause is outside the game code: a standalone probe of pause / step / resume passes, and the focused run passes 18/18. Run long play-mode suites with the editor in the foreground.
- **Edge-case "B + A together"** failed once in the full regression (virtual-keyboard timing) and passed on rerun and in two earlier runs. Treat it as flaky, not as a defect.
- **Not measured on a headset:** frame times, comfort, readability at Quest 2 resolution, HUD pitch against the real dash line, the intro's light sweep and fades. The perf figures are editor estimates (`Artifacts/Visual/perf-estimate.md`).
- **Product decisions pending (unchanged on purpose):** a serious violation with 4/5 still passes, and collisions are not recorded as violations.
- **Not covered by automated tests:** long-session memory growth on device, actual audio mix quality, offline launch on the headset (the build has no network dependency, but this was not verified on device).

## 4. Offline status
No runtime code makes network calls. All audio is shipped or synthesised at start, the font atlas is static, and all textures are local. Not verified on a headset.
