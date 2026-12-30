# Mobile engine integration

The V1 mobile target is the `ReactiveDB` engine on 64-bit Android phones/tablets and iOS/iPadOS devices. `ReactiveDB.UI` remains a desktop application. The native [MobileEngine sample](../samples/MobileEngine) references only the engine; it does not introduce a mobile dependency into the engine package.

Use `net11.0-android` or `net11.0-ios` with the .NET 11 mobile workloads. The sample targets Android API 26+ and iOS/iPadOS 15+. Android builds support `android-arm64` and `android-x64`; Apple builds support `ios-arm64`, `iossimulator-arm64`, and `iossimulator-x64`. 32-bit processes are excluded.

The [platform workflow](ExtendedPlatforms.md) compiles Android arm64 and iOS simulator arm64 on pull requests. Its iOS job selects Xcode 27.2 and installs the .NET 11 iOS workload set `11.0.101.1` on GitHub's standard `xcode-27` arm64 runner. Dispatch it with runner profile `none` to additionally compile Android x64. The x64 iOS simulator target remains a local Intel Mac check with Xcode 27.2 or later because the standard Xcode 27 GitHub runner is arm64. These are compilation checks; use a device or simulator for the smoke run below.

## Storage and application lifetime

Put `.dbrx` files and their sidecars in the application's private writable data directory. The sample uses Android `Context.FilesDir` and Apple `LocalApplicationData`. Keep the file and all sidecars together. Do not use a resource bundle, cache directory, external shared storage, or a cloud-synchronised directory as the active database location.

Await writes before reporting success. Dispose the database when its owner closes; cancellation and disposal of watch enumerators release the subscription. Mobile operating systems may suspend or terminate applications without delivering a final callback, so commit during normal foreground operation rather than relying on a shutdown handler. Back up a closed database or use a supported engine snapshot/export workflow.

Android selects POSIX `fsync` with Linux close-on-exec flags. iOS/iPadOS selects Darwin `F_FULLFSYNC` with Darwin close-on-exec flags, matching macOS. File and directory barrier failures remain errors. Successful reopen checks do not establish power-loss durability on every filesystem or storage device.

## Run the device smoke

The application starts a bounded smoke automatically. It creates a unique private database, creates a table, subscribes to committed snapshots, inserts a row, verifies the pushed value, checkpoints, disposes, reopens with a fresh schema, and checks the restored row and version. A successful run displays `PASS` and saves `result.txt` next to the database; failure displays the exception. Retain the result and device/OS details as qualification evidence. Relaunch creates another database, so prior evidence remains available.

On an Android development machine with a configured SDK and a connected 64-bit device or emulator:

```powershell
dotnet build samples/MobileEngine/MobileEngine.csproj -c Release -f net11.0-android -p:MobileEngineTargetFrameworks=net11.0-android -p:RuntimeIdentifier=android-arm64 -t:Run
adb logcat -s ReactiveDB.Mobile
```

`adb shell run-as org.reactivedb.mobileengine cat files/result.txt` reads the stored result of a Debug build. Android refuses this command for a Release build, so use the log there.

Use `android-x64` for an x64 emulator. The sample requires no network or shared-storage permission.

Start the activity with `--ez lifetime true` to test suspension and sudden ends. The application then keeps one database across launches. It logs `RESTORED` with the last row it finds, checks that no earlier row is missing, and logs `COMMITTED` after each finished commit. End the process at any time and start it again. `RESTORED` must not be lower than the last `COMMITTED` of the launch before.

```powershell
$activity = adb shell cmd package resolve-activity --brief org.reactivedb.mobileengine | Select-Object -Last 1
adb shell am start -n $activity --ez lifetime true
adb shell am force-stop org.reactivedb.mobileengine
```

On a Mac with the matching .NET iOS workload, Xcode, and an available simulator:

```sh
dotnet build samples/MobileEngine/MobileEngine.csproj -c Release -f net11.0-ios -p:MobileEngineTargetFrameworks=net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64 -t:Run
```

The iOS simulator recovery job runs on pull requests and full dispatches. It creates a fresh iPhone and iPad simulator in turn, requires a smoke PASS on the initial launch and on reopening, checks RESTORED 0 and three commits, then sends SIGKILL while the writer is active. On relaunch it requires another smoke PASS, checks that RESTORED is at least the last COMMITTED value observed before the kill, and verifies that another commit succeeds. Run the same check locally on a Mac after building the simulator app.

```sh
dotnet build samples/MobileEngine -c Release -f net11.0-ios -r iossimulator-arm64 -p:MobileEngineTargetFrameworks=net11.0-ios -warnaserror
dotnet run --file scripts/IosSimulatorRecovery.cs -c Release -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true -- iPhone samples/MobileEngine/bin/Release/net11.0-ios/iossimulator-arm64/MobileEngine.app
dotnet run --file scripts/IosSimulatorRecovery.cs -c Release -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true -- iPad samples/MobileEngine/bin/Release/net11.0-ios/iossimulator-arm64/MobileEngine.app
```

Use `iossimulator-x64` on an Intel Mac. Select an iPhone and an iPad simulator/device when qualifying both form factors. Physical Apple devices require a signing identity and provisioning profile configured for `org.reactivedb.mobileengine`; build with `ios-arm64` and the appropriate signing properties. Device builds use the platform's AOT pipeline. Inspect the displayed result and retrieve the application container using the normal Xcode device tooling.

## Qualification status

The shared smoke completed successfully on the Windows x64 host (committed version 2). Run the same host check with `dotnet run --project samples/MobileEngine/MobileEngine.csproj -c Release -f net11.0 -p:MobileEngineTargetFrameworks=net11.0`. The sample is an executable qualification harness, not evidence that a device has passed. iOS execution additionally requires a Mac with Xcode. Device execution, Release AOT/trimming qualification on Apple, suspend/resume testing, and hardware durability testing remain required before declaring a mobile deployment qualified.

| Target | Verification | Evidence |
| --- | --- | --- |
| Android emulator, x64 | **emulator or simulator** | Pixel 7 emulator on Android 16/API 36 passed push, checkpoint, reopen, background continuation and five process-kill recovery runs. |
| Physical Android, arm64 | **not verified** | Hosted arm64 build coverage does not establish a physical-device run. |
| iPhone simulator, arm64 | **build only** | Simulator app build is covered. The configured iPhone recovery CI job is pending. |
| iPad simulator, arm64 | **build only** | Simulator app build is covered. The configured iPad recovery CI job is pending. |
| Physical iPhone | **not verified** | No device execution evidence. |
| Physical iPad | **not verified** | No device execution evidence. |

**Android emulator, 29 December 2026.** The Release build for `android-x64` ran on the Pixel 7 emulator with Android 16 (API 36) on a Windows x64 host.

| Check | Result |
| --- | --- |
| Push, checkpoint and reopen | `PASS` in 5 of 5 launches |
| Background for 8 seconds, then return | The same process continued, and commits went on without a restart |
| Process ended during writes, 5 times | Each next launch restored the last reported commit: rows 275, 1,039, 2,384, 3,261 and 3,657 |

This covers the x64 build on an emulator. It does not cover arm64 hardware, a process that Android itself ends because of low memory, or a loss of power.
