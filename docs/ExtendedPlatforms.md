# Extended engine platform qualification

V1 targets native 64-bit desktop, server, container and embedded hosts. The engine is separate from ReactiveDB.UI, which remains a desktop application. Mobile and browser hosts have separate integration and persistence requirements. No 32-bit operating system or process is supported.

The [extended platform workflow](../.github/workflows/platform-engine.yml) supplies repeatable qualification, not a claim that every listed machine has already passed. Retain a successful run URL, commit, exact OS release, architecture, SDK/runtime, filesystem and libc for each deployment baseline. The historical strict hosted release matrix in [PlatformVerification.md](PlatformVerification.md) remains a separate, stronger release gate.

| Target | Architecture | Qualification route |
| --- | --- | --- |
| Windows 10 and Windows 11 desktop | x64 | Dispatch `windows10` or `windows11` on matching native hardware |
| Windows Server | x64 | Hosted Windows plus dispatch `windowsserver` for the deployed release |
| macOS | x64, arm64 | Native hosted jobs |
| Ubuntu | x64, arm64 | Native hosted jobs; Ubuntu SDK container on x64 |
| Debian | x64 | Run the local harness on a Debian installation and record its `/etc/os-release` |
| RHEL and Fedora | x64, arm64 | Dispatch `rhel` or `fedora` on the matching distribution |
| Raspberry Pi OS | arm64 | Dispatch `raspberrypi`; verifies architecture, distribution and Raspberry Pi device-tree identity |
| Docker with glibc and Alpine musl | x64 | Execute the harness inside each native SDK container |
| Embedded Linux | x64, arm64 | Dispatch `embedded` on the actual board and deployed filesystem |
| Android | arm64, x64 | Pull requests compile arm64; dispatch with profile `none` also compiles x64. Run the [mobile smoke](MobileEngine.md) on each device or emulator architecture |
| iOS and iPadOS | arm64 devices; arm64 and x64 simulators | Pull requests compile the arm64 simulator target on the GitHub `xcode-27` runner. The x64 simulator target remains a local Intel Mac check with Xcode 27.2 or later; device and signed release checks remain separate |
| Browser WebAssembly | Browser on a 64-bit OS | Pull requests compile the WASM sample; run the [IndexedDB smoke](BrowserStorage.md) in each target browser |

Pull requests run six jobs. The browser and mobile application hosts compile, the durable engine harness runs on Ubuntu x64 with .NET 11, the harness runs in the .NET 10 SDK container, and the [paged probe](PagedDatabase.md#reproduce-a-constrained-memory-run) runs in a container with less memory than its file. Dispatch with profile `none` expands this to both engine frameworks on all hosted desktop targets, the Ubuntu and Alpine SDK containers for both frameworks, and an Android x64 build. The .NET 11 iOS workload is installed with workload set `11.0.101.1` and Xcode 27.2 selected on the standard GitHub `xcode-27` arm64 runner. Dispatch with a hardware profile runs the two framework checks on that registered native runner. These jobs compile the application hosts independently of ReactiveDB.UI. Record the browser version or device model when running the applications on their targets, including reload after a write.

Provision a trusted runner with label `reactivedb-<profile>`, Git, the native .NET prerequisites and sufficient writable local storage. Dispatch only trusted revisions on self-hosted machines. Select the actual architecture; the harness rejects emulated SDK processes and 32-bit hosts. RHEL/Fedora checks use `/etc/os-release`; embedded qualification intentionally permits vendor distributions. The operating system must also satisfy the chosen .NET runtime's support requirements; Windows 10 lifecycle and SDK availability require deployment-specific assessment.

Both .NET 10 and .NET 11 run the same TUnit executable. Its tests open a real `.dbrx` file, subscribe to the initial database snapshot, commit rows, consume the newer reactive snapshot, close, recover the journal, publish a format-3 checkpoint and reopen the checkpoint. All checks use awaited TUnit assertions; cancellation bounds a failed watch without timing sleeps. Failure to flush files or directory entries fails qualification. This does not replace power-loss qualification on the actual storage device.

Run locally from the repository root:

```powershell
$env:REACTIVEDB_EXPECT_ARCH = 'x64' # arm64 on native Arm64 hardware
$env:REACTIVEDB_EXPECT_OS = 'windows' # linux or macos on those hosts
dotnet run --project samples/PlatformEngine -c Release -f net10.0 -p:TreatWarningsAsErrors=true -- --report-trx --results-directory artifacts/platform
dotnet run --project samples/PlatformEngine -c Release -f net11.0 -p:TreatWarningsAsErrors=true -- --report-trx --results-directory artifacts/platform
```

The workflow records `dotnet --info`, distribution/libc output for containers and uploads TRX results even on failure. Docker jobs execute the engine inside the target container rather than merely cross-compiling for its RID. Self-hosted jobs run only through explicit dispatch; an unavailable runner remains queued and cannot count as a passed platform. These extended lanes currently qualify JIT execution; Native AOT release qualification remains documented in the strict hosted matrix.
