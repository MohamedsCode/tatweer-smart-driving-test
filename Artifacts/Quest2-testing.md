# Quest 2 testing and rebuild

These checks require testing in the headset. They are not automatically verified by a successful build or launch.

- First-person seated driver view and comfortable head tracking.
- Controller steering, acceleration, braking and indicators.
- Dashboard speedometer and both side mirrors.
- Traffic lights, speed-limit warnings and voice instructions.
- Five-instruction progression; success with at least four completed instructions.
- Restart and New User actions.
- Stable collisions and smooth performance during an extended drive.

For offline testing, manually disable Wi-Fi in the headset after installation, close and relaunch the simulator from Unknown Sources, and test voice, traffic and progression. USB debugging can remain connected. Restore Wi-Fi when desired.

## Rebuild

In the Unity Editor, use **Desert Drive > Build Quest 2 Development APK**.

With the Editor closed, PowerShell:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe' -batchmode -projectPath 'C:\UnityProjects\VRRR' -buildTarget Android -executeMethod Quest2Build.Build -quit -logFile 'C:\UnityProjects\VRRR\Logs\Quest2-build.log'
```

Output: `Builds/Quest2/VRDrivingSimulator.apk`. Check `Builds/Quest2/build-result.txt` and the build log for success before installing. The command launches Unity asynchronously in some PowerShell environments, so returning to a prompt alone does not indicate success.

Bundled ADB: `C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe`.

Verified headset serial: `1WMHHA4GY02154`. Use an explicit serial for deployment. Package: `com.desertdrive.practice`.
