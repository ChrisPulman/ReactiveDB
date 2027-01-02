# Extended engine platform qualification

V1 targets native 64-bit desktop, server, container and embedded hosts. The engine is separate from ReactiveDB.UI, which remains a desktop application. Mobile and browser hosts have separate integration and persistence requirements. No 32-bit operating system or process is supported.

Windows desktop qualification uses Windows 11. Windows 10 is not a target.

The [extended platform workflow](../.github/workflows/platform-engine.yml) supplies repeatable qualification, not a claim that every listed machine has already passed. Retain a successful run URL, commit, exact OS release, architecture, SDK/runtime, filesystem and libc for each deployment baseline. The historical strict hosted release matrix in [PlatformVerification.md](PlatformVerification.md) remains a separate, stronger release gate.

| System | Architecture | Verification | Evidence | .NET |
| --- | --- | --- | --- | --- |
| Windows 11 | x64, arm64 | **native run** | PlatformEngine passed on x64 Windows 11 build 26320. The strict hosted matrix passed on Windows 11 25H2 Arm64. | 10, 11 |
| Windows Server | x64 | **native run** | Strict hosted matrix passed on Windows Server 2025 x64. | 10, 11 |
| macOS | x64, arm64 | **native run** | Hosted aggregate CI passed on both architectures. | 10, 11 |
| Ubuntu | x64, arm64 | **native run** | Hosted aggregate CI passed on both architectures. Ubuntu container recovery passed on both in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). | 10, 11 |
| Debian | x64, arm64 | **container** | Debian 12 container recovery passed on both architectures in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). | 11 |
| Native RHEL | x64, arm64 | **not verified** | Native hardware run pending. | 11 |
| UBI 9.8 | x64, arm64 | **container** | RHEL-compatible container recovery passed on both architectures in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). | 11 |
| Native Fedora | x64, arm64 | **not verified** | Earlier WSL2 evidence applies to the capacity profile in that guest. | 11 |
| Fedora 45 container | x64, arm64 | **container** | Container recovery passed on both architectures in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). | 11 |
| Raspberry Pi OS | arm64 | **not verified** | No Raspberry Pi board run. The [hosted userspace](#hosted-raspberry-pi-os-and-embedded-linux) passed on .NET 11. | 10, 11 |
| Alpine/musl | x64 | **container** | SDK-container checks passed. Alpine 3.23.3 recovery passed in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). | 10, 11 |
| Alpine/musl | arm64 | **container** | Alpine 3.23.3 recovery passed in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). | 11 |
| Docker | x64 | **container** | Standard and Alpine SDK-container checks passed on x64. The recovery lanes of all five distributions passed in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). | 10, 11 |
| 64-bit embedded Linux | x64, arm64 | **not verified** | No embedded board run. The [hosted OpenWrt x64 userspace](#hosted-raspberry-pi-os-and-embedded-linux) passed on .NET 11. | 10, 11 |
| Android emulator | x64 | **emulator or simulator** | Pixel 7 Android 16/API 36 emulator passed push, checkpoint, reopen and process recovery. | 11 |
| Physical Android | arm64 | **not verified** | No physical-device run. | 11 |
| iOS/iPadOS simulator | arm64 | **emulator or simulator** | iPhone 18 Pro Max and iPad mini simulators with iOS 27.2 kept each observed commit through SIGKILL in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). | 11 |
| Physical iPhone/iPad | arm64 | **not verified** | No physical-device run. | 11 |
| Playwright Chromium and Firefox | x64 | **native run** | The 30 December review passed on Windows 11. All 14 cases also passed on Ubuntu 24.04 in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). | 10 |
| Playwright WebKit | x64 | **native run** | All 7 cases passed on Ubuntu 24.04 in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). On Windows the 30 December review passed 2/7, with five timeouts. See [browser runs](#browser-runs). | 10 |
| Safari | 64-bit | **not verified** | No run evidence. | 10 |
| Mobile browsers | 64-bit | **not verified** | No run evidence. | 10 |

These results predate beta qualification. Repeat the required gates on the release commit. Physical devices remain **not verified**.

The aggregate test evidence and hosted run are recorded in [V1 expansion](V1Expansion.md#m9-review-evidence-for-r25). The new `linux-distribution-recovery` job runs Debian and Alpine on native x64 and Arm64 runners on pull requests. A manual run with profile `none` adds UBI, Fedora and Ubuntu on both architectures. Each lane publishes .NET 11 self-contained executables for the target libc. It runs PlatformEngine and the [abrupt writer drill](../scripts/AbruptWriterRecovery.cs) in the same digest-pinned image. The drill kills the writer after an acknowledged commit and during serialization of an unacknowledged row, then checks the exact recovered rows and version after each kill.

The `ios-simulator-recovery` job launches fresh iPhone and iPad simulators on pull requests and full dispatches. It checks the smoke at each launch and compares the last observed commit before SIGKILL with the restored row count. The `browser-engines` job runs the [browser tests](#browser-runs) in three engines. The existing workflow also builds the application hosts independently of ReactiveDB.UI and runs the [paged probe](PagedDatabase.md#reproduce-a-constrained-memory-run) under a memory limit. Manual profile `none` runs both engine frameworks on the hosted desktop targets and the standard and Alpine SDK containers. A hardware profile dispatch runs the two frameworks on the registered native runner. Record the browser version or device model when running an application on its target.

Provision a trusted runner with label `reactivedb-<profile>`, Git, the native .NET prerequisites and sufficient writable local storage. Dispatch only trusted revisions on self-hosted machines. Select the actual architecture; the harness rejects emulated SDK processes and 32-bit hosts. RHEL/Fedora checks use `/etc/os-release`; embedded qualification intentionally permits vendor distributions. The operating system must also satisfy the chosen .NET runtime's support requirements.

Both .NET 10 and .NET 11 run the same TUnit executable. Its tests open a real `.dbrx` file, subscribe to the initial database snapshot, commit rows, consume the newer reactive snapshot, close, recover the journal, publish a format-3 checkpoint and reopen the checkpoint. All checks use awaited TUnit assertions; cancellation bounds a failed watch without timing sleeps. Failure to flush files or directory entries fails qualification. This does not replace power-loss qualification on the actual storage device.

Run locally from the repository root on the target machine. Set the hardware profile listed in the table when qualifying a specific deployment.

```powershell
$env:REACTIVEDB_EXPECT_ARCH = 'x64' # arm64 on native Arm64 hardware
$env:REACTIVEDB_EXPECT_OS = 'windows' # linux or macos on those hosts
$env:REACTIVEDB_EXPECT_PROFILE = 'windows11' # use the matching profile, or omit for a generic desktop run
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

### Hosted Raspberry Pi OS and embedded Linux

Both hosted targets passed on 31 December 2026 in [run 52993967339](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52993967339) and again for the merged revision in [run 53018167040](https://github.com/ChrisPulman/ReactiveDB/actions/runs/53018167040), on .NET 11 only. Physical Raspberry Pi and embedded boards remain **not verified**. The `linux-userspace-recovery` matrix runs on pushes to `main` and manual dispatches with profile `none`. Allow 30 minutes per job. Pull requests are excluded.

| Evidence label | Official image and SHA-256 | Identity checks |
| --- | --- | --- |
| Raspberry Pi OS userspace on a hosted Arm64 kernel | [Raspberry Pi OS Lite 64-bit Bookworm, 13 May 2025](https://downloads.raspberrypi.com/raspios_lite_arm64/images/raspios_lite_arm64-2025-05-13/2025-05-13-raspios-bookworm-arm64-lite.img.xz) · `62d025b9bc7ca0e1facfec74ae56ac13978b6745c58177f081d39fbb8041ed45` | On `ubuntu-24.04-arm`, mount partition 2 read-only and import its root into Docker. Require Debian 12, the dated Raspberry Pi reference in `/etc/rpi-issue`, Arm64 dpkg and aarch64 uname. Run `linux-arm64` with glibc. |
| OpenWrt userspace on a hosted x64 kernel | [OpenWrt 24.10.5 x86-64 root filesystem](https://downloads.openwrt.org/releases/24.10.5/targets/x86/64/openwrt-24.10.5-x86-64-rootfs.tar.gz) · `fb3245bce37575f1fc9cc467909c37c5b12e49bf7993a34cd19893511bccf40e` | On `ubuntu-24.04`, import the root archive and require OpenWrt 24.10.5, board x86/64, x86_64 release metadata and uname, and musl 1.2.5. |

OpenWrt is an embedded networking distribution. Its x86-64 target uses the [`linux-musl-x64` runtime](https://learn.microsoft.com/dotnet/core/rid-catalog) and exceeds the [.NET 11 musl minimum](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md) of 1.2.3. Microsoft does not list OpenWrt as a supported distribution. The [runner script](../scripts/HostedLinuxUserspace.cs) verifies every archive before use and adds the shared libraries from two SHA-256-pinned OpenWrt packages, `libstdcpp6` 13.3.0-r4 and `libopenssl3` 3.0.22-r1, through the read-only payload. Both lanes use invariant globalization and leave locale-specific behaviour untested.

The images contain components under individual licences. See the [Raspberry Pi OS software bill of materials](https://downloads.raspberrypi.com/raspios_lite_arm64/images/raspios_lite_arm64-2025-05-13/2025-05-13-raspios-bookworm-arm64-lite.sbom.xz) and package copyright files, and [OpenWrt licensing](https://github.com/openwrt/openwrt/blob/v24.10.5/COPYING) (GPL-2.0-only for the project, with separate component licences).

Each job checks the runner, imported image and process architectures. The network-disabled container runs the four PlatformEngine cases and both abrupt writer checks with self-contained .NET 11 executables. Retain the `platform-*-net11-recovery` artifact with the revision, SDK, image hashes, OS release, uname, libc, database temporary filesystem, runtime, TRX and kill results. Missing or skipped cases fail the job. Neither lane boots a guest kernel or exercises board storage. The separate `raspberrypi` hardware profile still requires a Raspberry Pi device-tree model.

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

The `browser-engines` job uses Ubuntu 24.04, installs the .NET 10 WebAssembly workload and has a 30-minute job limit. It passed all 21 cases for commit `09e472d3` in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489).

Results on 29 December 2026 with Playwright 1.66.1, the .NET 11 SDK and the `net10.0` sample:

| Engine | Version | Ubuntu 24.04 x64 | Windows 11 x64 |
| --- | --- | --- | --- |
| Chromium | 161.0.8219.4 | 7 of 7 cases | 7 of 7 cases |
| Firefox | 162.0.1 | 7 of 7 cases | 7 of 7 cases |
| WebKit | 27.2 | 7 of 7 cases | 7 of 7 cases |

The Ubuntu run used the commands of the job in a new system with four processors, on the same computer as the Windows run. Building took 96 seconds, installing the browsers 57 seconds and the tests 135 seconds. A second run of the tests passed as well.

**R25 candidate, 30 December 2026.** On this Windows 11 x64 computer, the Release .NET 10 browser suite passed 7/7 on Chromium and 7/7 on Firefox. WebKit 27.2 passed 2/7. The other five reached the three-minute deadline in the foreign-Origin and missing-session, quota, earlier-image, missing-data and restart cases. Historical WebKit qualification rests on the hosted Ubuntu run; the beta release commit still requires its own hosted browser gate. WebKit on Windows has no product that uses it.

Limits of these runs:

- WebKit is the engine of Safari, but this build is not Safari. Safari on macOS and iOS, mobile browsers and the branded Chrome, Edge and Firefox releases are not covered.
- The browsers are told to accept the certificate of the test. The TLS connection is real, but the trust decision of the browser is not tested.
- Host, proxy and browser run on one computer. A deployed proxy with its own time limits, HTTP/2 or HTTP/3 to the browser, and mobile networks are not covered.
- The quotas are real errors of the browsers with a small limit: 2 MB in Chromium through its debugging protocol, 10 MB in Firefox through a setting, and the fixed limit of about 1 GB in WebKit, which the test fills first. The Firefox setting has no effect together with a profile directory, so this case uses a temporary profile.
- After a quota error, this WebKit build on Linux refuses to open any IndexedDB database of the site, also for reading, until the browser starts again. The stored images are unchanged after that. On Windows the storage stays usable. The WebKit case therefore checks the images after a restart.
- Eviction by the browser under disk pressure and private browsing are not covered.
