# Platform verification

All 12 jobs run the Release build with warnings as errors, verify that StyleSharp, PerformanceSharp, and SecuritySharp resolve to 5.6.2 in every solution project for the job's target framework, run the full TUnit suite with exact 100% library line and branch coverage, publish and execute the isolated Native AOT package consumer, and run the operational recovery drill. Roslynator has its own version pin. The packaged consumer records the resolved runtime pack and package hashes in the job summary.

The platform report rejects OS, OS/process architecture and RID mismatches before testing. On both Linux lanes it requires `ID=ubuntu` and `VERSION_ID=26.04` from `/etc/os-release`; on both macOS lanes it requires product major 26 from `/usr/bin/sw_vers -productVersion`. On Windows it reads the documented, non-elevated `InstallationType` value from `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion` and the OS build from .NET's `Environment.OSVersion`: the x64 lane requires `Server` build 26100 (Windows Server 2025) and the Arm64 lane requires `Client` build 26200 (Windows 11 version 25H2). Server Core and other Windows builds are rejected; they are not qualified. `RuntimeInformation.OSDescription` and the product name are recorded but not used to classify the role. Missing or unexpected metadata fails the job.

Job summaries record the checked release metadata, filesystem, culture, time zone, runtime, observed C library and toolchain information. On Linux the report records `ldd --version` output through the same checked process probe as the toolchain, without native calls. glibc exits successfully; musl prints its version with a non-zero exit, which is recorded rather than rejected. These checks are the evidence for the supported configurations below; they do not establish support for any older OS or libc version.

The TUnit suite includes repeated process recovery cycles, the Native AOT Smoke consumer reopens its database and replays journal writes that were never checkpointed, and `scripts/RecoveryDrill.cs` exercises operational backup, restore, verification, and damage handling. The drill runs last so its single-framework restore does not replace the two-framework assets before packaging.

## Support status

ReactiveDB supports exactly the configurations below for both `net10.0` and `net11.0`, JIT and Native AOT. Support is limited to what CI runs on every pull request and release. A release-line check detects unexpected image changes; it does not establish an independently tested minimum patch level. Each job summary records the exact OS description, runtime, RID and, on Linux, the `ldd --version` C library output.

| Qualified OS release | Architecture | RID | Workflow runner label | Runner image observed in qualification | C library |
| --- | --- | --- | --- | --- | --- |
| Windows Server 2025 | x64 | `win-x64` | `windows-latest` | `windows-2025-vs2026` | n/a |
| Windows 11 version 25H2 | Arm64 | `win-arm64` | `windows-11-vs2026-arm` | `windows-11-vs2026-arm64` | n/a |
| Ubuntu 26.04 LTS | x64 | `linux-x64` | `ubuntu-latest` | `ubuntu-26.04` | glibc shipped with Ubuntu 26.04 |
| Ubuntu 26.04 LTS | Arm64 | `linux-arm64` | `ubuntu-26.04-arm` | `ubuntu-26.04-arm` | glibc shipped with Ubuntu 26.04 |
| macOS 26 | Arm64 | `osx-arm64` | `macos-latest` | `macos-26-arm64` | n/a |
| macOS 26 | x64 | `osx-x64` | `macos-26-intel` | `macos-26` | n/a |

The images above were confirmed in [run 50296321802](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50296321802), which passed all 12 jobs for [#542](https://github.com/ChrisPulman/ReactiveDB/pull/542). That run observed Ubuntu 26.04.1 LTS on both architectures, macOS 26.7.3 on both architectures, and Windows `10.0.26100` on x64 and `10.0.26200` on Arm64. These are point-in-time observations, not minimum versions. The Windows build guard pins the observed release line (26100 for Server 2025, 26200 for Windows 11 version 25H2) to detect image moves; it does not change the support claims in the table or establish that earlier Windows 11 versions are supported. Other platforms are unsupported until they are added to the matrix, including older OS versions, other Linux distributions, musl-based Linux (for example Alpine), 32-bit processes, mobile, browser and sandboxed hosts. They may work, but are not verified. The .NET runtime's own [OS support policy](https://github.com/dotnet/core/blob/main/os-lifecycle-policy.md) also applies. Qualify replacement hosted images before updating the documented baseline and the guard.

Durability guarantees are covered separately by R07 ([#326](https://github.com/ChrisPulman/ReactiveDB/issues/326)); this table states only where the build, tests, recovery cycles and Native AOT consumer pass.

All 12 jobs in the [R12 qualification run](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50410085649) passed the strict build, analyzer version check, full TUnit suite, exact library coverage, packaged Native AOT consumer and operational recovery drill. For [R12](https://github.com/ChrisPulman/ReactiveDB/issues/329), **zero warnings** means zero compiler or analyzer warnings from ReactiveDB; it does not mean that upstream native tools emit no diagnostics. The workflow runs for pull requests and releases, not for pushes to `main`. Cite the pull request or release run that tested a revision.

### Known upstream warning: macOS 26 Arm64, .NET 11 Native AOT

The [Arm64 macOS .NET 11 job](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50410085649/job/155534017217) recorded four `dsymutil` warnings from the `Microsoft.NETCore.App.Runtime.NativeAOT.osx-arm64` 11.0.1 runtime pack: duplicate debug-map entries for `contract-descriptor.c.o` and `contractpointerdata.cpp.o`, and missing Clang module caches for `_SwiftConcurrencyShims` and `Foundation`. [dotnet/runtime#138018](https://github.com/dotnet/runtime/issues/138018) reproduces these symptoms in a plain console app. These are upstream native tool diagnostics, not ReactiveDB compiler or analyzer warnings. The native executable runs successfully, but its debug information can be incomplete. The warnings remain visible and symbol generation stays enabled.

.NET 10 on macOS prints the same `dsymutil` text when an application links AES-GCM, which encrypted Parquet uses. Unlike .NET 11, its build targets turn that text into an MSBuild warning, so `dotnet publish -warnaserror` fails. This repository imports [AppleSymbols.targets](../eng/AppleSymbols.targets) to create the same symbol bundle without that conversion. An application that publishes with `-warnaserror` for `net10.0` on macOS can copy the file as its `Directory.Build.targets`, or set `StripSymbols` to `false`.

## Workflow details

Runner labels and CPU architectures follow the [GitHub hosted runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners).

The reusable release inputs and Windows x64/net11 unsigned-nuget artifact remain unchanged. No additional artifact uploads are introduced.

[setup-dotnet](https://github.com/actions/setup-dotnet) defaults to host OS architecture; runtime checks reject an emulated SDK. The [Windows Arm image inventory](https://github.com/actions/runner-images/blob/main/images/windows/Windows11-VS2026-Arm64-Readme.md) includes Bash, supporting the existing shell contract. SDK and available clang/cmake versions are captured by C# with checked process status. Tools absent from PATH are reported explicitly; Native AOT compilation remains mandatory.

## Extended V1 engine targets

The table above records the strict hosted release qualification and its historical evidence. Additional V1 desktop, server, Linux distribution, glibc/musl container and embedded 64-bit targets now have a separate [repeatable engine qualification workflow](../.github/workflows/platform-engine.yml) and [deployment instructions](ExtendedPlatforms.md). A target becomes qualified for a particular deployment baseline only after its native lane passes and the run evidence is retained. Adding these lanes does not retroactively establish successful execution on unavailable hardware, widen the historical Native AOT evidence, support 32-bit hosts, or extend ReactiveDB.UI beyond desktop systems.
