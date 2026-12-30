# Extended engine platform qualification

V1 targets native 64-bit desktop, server, container and embedded hosts. The engine is separate from ReactiveDB.UI, which remains a desktop application. Mobile and browser hosts have separate integration and persistence requirements. No 32-bit operating system or process is supported.

The [extended platform workflow](../.github/workflows/platform-engine.yml) supplies repeatable qualification, not a claim that every listed machine has already passed. Retain a successful run URL, commit, exact OS release, architecture, SDK/runtime, filesystem and libc for each deployment baseline. The historical strict hosted release matrix in [PlatformVerification.md](PlatformVerification.md) remains a separate, stronger release gate.

| System | Architecture | Evidence and remaining qualification | .NET |
| --- | --- | --- | --- |
| Windows 10 | x64 | Unproven. Run the native command below with profile `windows10` on a Windows 10 machine. | 10, 11 planned |
| Windows 11 | x64, arm64 | Native PlatformEngine smoke passed on x64 Windows 11 Pro Insider Preview, build 26320. The strict hosted matrix passed on Windows 11 25H2 Arm64. The `windows11` hardware profile checks deployed x64 releases. | 10, 11 |
| Windows Server | x64 | The strict hosted matrix passed on Windows Server 2025 x64. Use profile `windowsserver` for the deployed Server release. Hosted Windows Arm64 evidence is from Windows 11. | 10, 11 |
| macOS | x64, arm64 | Hosted aggregate CI passed on both architectures. | 10, 11 |
| Ubuntu | x64, arm64 | Hosted Linux aggregate CI passed on both architectures. Ubuntu 24.04 containers have an additional `linux-distribution-recovery` lane pending a CI run. | 10, 11 hosted; 11 in the new lane |
| Debian | x64, arm64 | Debian 12.12 slim container lanes configured. Pending CI execution. | 11 |
| RHEL | x64, arm64 | RHEL 9-compatible UBI 9.8 container lanes configured. Pending CI execution. Run the native command with profile `rhel` to qualify a RHEL deployment. | 11 in UBI; 10, 11 native command |
| Fedora | x64, arm64 | Fedora 45 container lanes configured. Pending CI execution. Run the native command with profile `fedora` for a deployed system. | 11 in containers; 10, 11 native command |
| Raspberry Pi OS | arm64 | Unproven on a Raspberry Pi. Run the native command with profile `raspberrypi` on a board running 64-bit Raspberry Pi OS. | 10, 11 planned |
| Alpine/musl | x64, arm64 | Existing SDK containers passed on x64. Alpine 3.23.3 recovery lanes cover both architectures and are pending CI execution. | 10, 11 on existing x64 lane; 11 in the new lanes |
| Docker | x64, arm64 | Existing standard and Alpine SDK container checks passed on x64. The new distro lanes run self-contained executables in the target userland and are pending CI execution. | 10, 11 on existing x64 lanes; 11 in the new lanes |
| 64-bit embedded Linux | x64, arm64 | Unproven on an embedded board. Run the native command with profile `embedded` on the actual filesystem and device. | 10, 11 planned |
| Android | x64, arm64 | The Pixel 7 API 36 x64 emulator passed push, checkpoint, reopen and process recovery. Hosted Arm64 build coverage. Physical devices unproven. [Mobile evidence and device commands](MobileEngine.md) | 11 |
| iOS | arm64 | Hosted simulator build coverage. iPhone simulator recovery lane pending CI execution. Physical devices unproven. [Mobile device commands](MobileEngine.md) | 11 |
| iPadOS | arm64 | Hosted simulator build coverage. iPad simulator recovery lane pending CI execution. Physical devices unproven. [Mobile device commands](MobileEngine.md) | 11 |
| Browser WebAssembly | Browser on a 64-bit OS | Storage and links passed in Chromium, Firefox and WebKit on Ubuntu 24.04 x64 and Windows 11 x64. The CI job `browser-engines` repeats this on Linux. Safari and mobile browsers are not covered. See [browser runs](#browser-runs) | 10 |

The aggregate test evidence and hosted run are recorded in [V1 expansion](V1Expansion.md#m9-review-evidence-for-r25). The new `linux-distribution-recovery` job runs Debian and Alpine on native x64 and Arm64 runners on pull requests. A manual run with profile `none` adds UBI, Fedora and Ubuntu on both architectures. Each lane publishes .NET 11 self-contained executables for the target libc. It runs PlatformEngine and the [abrupt writer drill](../scripts/AbruptWriterRecovery.cs) in the same digest-pinned image. The drill kills the writer after an acknowledged commit and during serialization of an unacknowledged row, then checks the exact recovered rows and version after each kill.

The `ios-simulator-recovery` job launches fresh iPhone and iPad simulators on pull requests and full dispatches. It checks the smoke at each launch and compares the last observed commit before SIGKILL with the restored row count. The `browser-engines` job runs the [browser tests](#browser-runs) in three engines. The existing workflow also builds the application hosts independently of ReactiveDB.UI and runs the [paged probe](PagedDatabase.md#reproduce-a-constrained-memory-run) under a memory limit. Manual profile `none` runs both engine frameworks on the hosted desktop targets and the standard and Alpine SDK containers. A hardware profile dispatch runs the two frameworks on the registered native runner. Record the browser version or device model when running an application on its target.

Provision a trusted runner with label `reactivedb-<profile>`, Git, the native .NET prerequisites and sufficient writable local storage. Dispatch only trusted revisions on self-hosted machines. Select the actual architecture; the harness rejects emulated SDK processes and 32-bit hosts. RHEL/Fedora checks use `/etc/os-release`; embedded qualification intentionally permits vendor distributions. The operating system must also satisfy the chosen .NET runtime's support requirements; Windows 10 lifecycle and SDK availability require deployment-specific assessment.

Both .NET 10 and .NET 11 run the same TUnit executable. Its tests open a real `.dbrx` file, subscribe to the initial database snapshot, commit rows, consume the newer reactive snapshot, close, recover the journal, publish a format-3 checkpoint and reopen the checkpoint. All checks use awaited TUnit assertions; cancellation bounds a failed watch without timing sleeps. Failure to flush files or directory entries fails qualification. This does not replace power-loss qualification on the actual storage device.

Run locally from the repository root on the target machine. Set the hardware profile listed in the table when qualifying a specific deployment.

```powershell
$env:REACTIVEDB_EXPECT_ARCH = 'x64' # arm64 on native Arm64 hardware
$env:REACTIVEDB_EXPECT_OS = 'windows' # linux or macos on those hosts
$env:REACTIVEDB_EXPECT_PROFILE = 'windows10' # use the matching profile, or omit for a generic desktop run
dotnet run --project samples/PlatformEngine -c Release -f net10.0 -p:TreatWarningsAsErrors=true -- --report-trx --results-directory artifacts/platform
dotnet run --project samples/PlatformEngine -c Release -f net11.0 -p:TreatWarningsAsErrors=true -- --report-trx --results-directory artifacts/platform
```

On Linux, use the same commands with environment variables exported in your shell. The following commands qualify Raspberry Pi OS.

```bash
export REACTIVEDB_EXPECT_ARCH=arm64 REACTIVEDB_EXPECT_OS=linux REACTIVEDB_EXPECT_PROFILE=raspberrypi
dotnet run --project samples/PlatformEngine -c Release -f net11.0 -p:TreatWarningsAsErrors=true -- --report-trx --results-directory artifacts/platform
dotnet run --file scripts/AbruptWriterRecovery.cs -c Release -p:TreatWarningsAsErrors=true
```

The workflow captures SDK, distribution and libc information, and uploads the available TRX and recovery logs. Docker jobs execute the engine inside the target container rather than merely cross-compiling for its RID. Self-hosted jobs run only through explicit dispatch; an unavailable runner remains queued and cannot count as a passed platform. These extended lanes currently qualify JIT execution; Native AOT release qualification remains documented in the strict hosted matrix.

## Browser runs

`tests/ReactiveDB.Browser.EndToEndTests` publishes `samples/BrowserStorage` for `net10.0` and drives it in the complete Chromium, Firefox and WebKit builds of Playwright without a window. The page comes from a local reverse proxy with TLS. Its certificate is made in memory for each test. The host behind the proxy accepts only requests that the proxy has received over TLS, and it checks the browser Origin and a session cookie before each WebSocket upgrade.

Each case runs in all three engines:

| Case | What is checked |
| --- | --- |
| `DataSurvivesReloadAndRestart` | Saved SQL rows are there after a reload of the page and after a restart of the browser with the same profile. An unsaved row is not. A reactive query reports each new row. The checkpoint of an early release opens. |
| `LostDataIsReported` | The sample reports a failure when its IndexedDB data is gone. |
| `ImagesOfTheEarlierPackageOpen` | Images in the storage layout of the earlier package open after the update. That package can no longer open the storage. |
| `TwoTabsLoseNoData` | A tab with older data gets the conflict, reloads and saves. When two tabs save at the same time, exactly one of them gets the conflict. All rows are there at the end. |
| `QuotaErrorKeepsTheStoredImage` | The browser refuses an image with its own quota error. The stored image has the same bytes as before, and a smaller save works afterwards, in WebKit after a restart. |
| `LinkWorksBehindTheProxy` | Query, command, live query and a denied command over `wss`. The proxy then cuts the connection and answers two upgrades with 503. The link connects again and shows a row that was added during the loss. |
| `ForeignPagesAndMissingSessionsAreRefused` | The host refuses a browser without a session and a page of another origin before the upgrade. |

Install the browsers once and run the cases from the repository root. Playwright stores the browsers in the user profile, never in the repository. On Linux add `--with-deps` to the second command, which installs system packages and needs administrator rights. A minimal Linux system needs the package `libatomic1` before that:

```powershell
dotnet build tests/ReactiveDB.Browser.EndToEndTests -c Release -warnaserror
pwsh tests/ReactiveDB.Browser.EndToEndTests/bin/Release/net10.0/playwright.ps1 install --no-shell chromium firefox webkit
dotnet run --no-build --project tests/ReactiveDB.Browser.EndToEndTests -c Release
```

The job `browser-engines` runs the same commands on `ubuntu-24.04` with a limit of 20 minutes and without retries. The WebAssembly workload is not needed.

Results on 29 December 2026 with Playwright 1.66.1, the .NET 11 SDK and the `net10.0` sample:

| Engine | Version | Ubuntu 24.04 x64 | Windows 11 x64 |
| --- | --- | --- | --- |
| Chromium | 161.0.8219.4 | 7 of 7 cases | 7 of 7 cases |
| Firefox | 162.0.1 | 7 of 7 cases | 7 of 7 cases |
| WebKit | 27.2 | 7 of 7 cases | 7 of 7 cases |

The Ubuntu run used the commands of the job in a new system with four processors, on the same computer as the Windows run. Building took 96 seconds, installing the browsers 57 seconds and the tests 135 seconds. A second run of the tests passed as well. The first run on a GitHub runner is not part of this record.

Limits of these runs:

- WebKit is the engine of Safari, but this build is not Safari. Safari on macOS and iOS, mobile browsers and the branded Chrome, Edge and Firefox releases are not covered.
- The browsers are told to accept the certificate of the test. The TLS connection is real, but the trust decision of the browser is not tested.
- Host, proxy and browser run on one computer. A deployed proxy with its own time limits, HTTP/2 or HTTP/3 to the browser, and mobile networks are not covered.
- The quotas are real errors of the browsers with a small limit: 2 MB in Chromium through its debugging protocol, 10 MB in Firefox through a setting, and the fixed limit of about 1 GB in WebKit, which the test fills first. The Firefox setting has no effect together with a profile directory, so this case uses a temporary profile.
- After a quota error, this WebKit build on Linux refuses to open any IndexedDB database of the site, also for reading, until the browser starts again. The stored images are unchanged after that. On Windows the storage stays usable. The WebKit case therefore checks the images after a restart.
- Eviction by the browser under disk pressure and private browsing are not covered.
