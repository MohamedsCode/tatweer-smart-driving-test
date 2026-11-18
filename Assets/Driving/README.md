# TATWEER Smart Driving Test — implementation status

Open Assets/Driving/DrivingCity.unity. This is an initial prototype, NOT the completed requested simulator.

Implemented: procedural city and replaceable SUV-inspired cockpit; Rigidbody driving with a 40 km/h cap; right grip tilt steering, trigger throttle/brake, X/Y indicators; desktop WASD/Q/E/Enter/P/R controls; live horizontal physics speed; sequential checkpoints; collision deductions; local score saving; embedded speech generated with Windows speech synthesis. Android OpenXR, Quest Touch profile, head pose bindings and ARM64 IL2CPP are configured.

Validation: scene generator ran successfully through Unity MCP. Editor play smoke test found the vehicle, dashboard, six checkpoints and loaded welcome recording with no runtime console errors. Vertical settling caused a false speed reading; display was corrected to use horizontal velocity. This is not a full driving or headset test.

Incomplete: accurate Nissan geometry, analog gauges, wheel rolling, indicator sound/cancellation, reliable wrong-turn/stop/red-light assessment, proper menus and recenter/reset fade, Input System controller action assets, route-specific instructions, performance optimization and headset testing. Signals are decorative green. Checkpoints are proximity-based; they do not validate turns. Collision score currently supplies the only deductions. The city has nine junctions, exceeding the requested four to six. No claim of exact vehicle accuracy, stable 72 FPS, comfort, or production readiness is made.

## Editing
- DrivingSimulator.cs contains controls, physics, basic route and scoring. Adjust maxSpeed and sensitivity in its Inspector.
- DrivingSceneBuilder.cs generates geometry. The current saved scene includes additional OpenXR head tracking setup applied through MCP; rebuilding the scene will require reapplying that component. The builder is intended for first generation and does not safely update existing material assets.
- Modify checkpoints on the vehicle component to edit the route.
- Replace Resources/Voice WAV files with recordings using the same names. Configure compressed audio import before final release.
- Replace visual children of the vehicle while retaining its Rigidbody, controller references, and camera origin. Reassign the steering-wheel transform and dashboard texts.
- Quality assets remain the project's URP defaults and require Quest tuning.

## Android
Build Assets/Driving/DrivingCity.unity with Android, IL2CPP and ARM64. OpenXR Android loader, Meta Quest feature and Oculus Touch profile are enabled. Development build output requested at Builds/Android/TatweerSmartDrivingTest.apk. Build outcome is tracked separately in BUILD_STATUS.txt.
When an APK is available and developer mode is enabled on a connected Quest, install using `adb install -r Builds/Android/TatweerSmartDrivingTest.apk`. Physical device verification must cover tracking, controller input, comfort, 72 FPS, audio, offline restart, persistence and full route completion.
