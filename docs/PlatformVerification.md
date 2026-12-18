# Platform verification

Both net10.0 and net11.0 run on Ubuntu x64/arm64, Windows x64/arm64 and macOS arm64/Intel. Existing build, coverage and Native AOT package consumer checks remain enabled in all 12 jobs.

The platform report rejects OS, OS/process architecture and RID mismatches before testing. Job summaries record filesystem, culture, time zone, runtime, observed C library and toolchain information. On Linux the report records `ldd --version` output through the same checked process probe as the toolchain, without native calls. glibc exits successfully; musl prints its version with a non-zero exit, which is recorded rather than rejected. These checks establish evidence for hosted images, not minimum OS or libc support.

Every job runs persistence recovery twice: the TUnit suite includes the repeated process recovery cycles, and the Native AOT Smoke consumer reopens its database and replays journal writes that were never checkpointed.

## Support status

ReactiveDB does not yet publish supported operating systems, minimum OS versions or minimum libc versions. The jobs above are verified configurations, not a support statement. Publishing supported platforms requires an owner decision and verification on the minimum versions themselves (R12, [#329](https://github.com/ChrisPulman/ReactiveDB/issues/329)).

The workflow runs for pull requests and releases, not for pushes to `main`. A merged commit therefore has no CI run of its own; cite the pull request or release run that tested it.

On macOS Arm64 with .NET 11, the Native AOT consumer publish reports native debug-symbol warnings from the `microsoft.netcore.app.runtime.nativeaot.osx-arm64` 11.0.1 runtime pack: duplicate `contract-descriptor.c.o` and `contractpointerdata.cpp.o` debug map entries, and missing `_SwiftConcurrencyShims` and `Foundation` module caches. They come from the runtime pack's static libraries, not ReactiveDB code, and do not fail the job. The executable runs successfully, but its debug information can be incomplete. They recur in [run 50227217756](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50227217756/job/154908489930). Recheck after a runtime pack update; do not suppress them.

Runner labels and CPU architectures follow the [GitHub hosted runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners).

The reusable release inputs and Windows x64/net11 unsigned-nuget artifact remain unchanged. No additional artifact uploads are introduced.

[setup-dotnet](https://github.com/actions/setup-dotnet) defaults to host OS architecture; runtime checks reject an emulated SDK. The [Windows Arm image inventory](https://github.com/actions/runner-images/blob/main/images/windows/Windows11-VS2026-Arm64-Readme.md) includes Bash, supporting the existing shell contract. SDK and available clang/cmake versions are captured by C# with checked process status. Tools absent from PATH are reported explicitly; Native AOT compilation remains mandatory.
