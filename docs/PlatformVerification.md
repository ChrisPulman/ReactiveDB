# Platform verification

Both net10.0 and net11.0 run on Ubuntu x64/arm64, Windows x64/arm64 and macOS arm64/Intel. Existing build, coverage and Native AOT package consumer checks remain enabled in all 12 jobs.

The platform report rejects OS, OS/process architecture and RID mismatches before testing. Job summaries record filesystem, culture, time zone, runtime and toolchain information. These checks establish evidence for hosted images, not minimum OS support.

Runner labels and CPU architectures follow the [GitHub hosted runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners).

The reusable release inputs and Windows x64/net11 unsigned-nuget artifact remain unchanged. No additional artifact uploads are introduced.

[setup-dotnet](https://github.com/actions/setup-dotnet) defaults to host OS architecture; runtime checks reject an emulated SDK. The [Windows Arm image inventory](https://github.com/actions/runner-images/blob/main/images/windows/Windows11-VS2026-Arm64-Readme.md) includes Bash, supporting the existing shell contract. SDK and available clang/cmake versions are captured by C# with checked process status. Tools absent from PATH are reported explicitly; Native AOT compilation remains mandatory.
