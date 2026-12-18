# Platform verification

Both net10.0 and net11.0 run on Ubuntu x64/arm64, Windows x64/arm64 and macOS arm64/Intel. Existing build, coverage and Native AOT package consumer checks remain enabled in all 12 jobs.

The platform report rejects OS, OS/process architecture and RID mismatches before testing. Job summaries record filesystem, culture, time zone, runtime and toolchain information. These checks establish evidence for hosted images, not minimum OS support.

Runner labels and CPU architectures follow the [GitHub hosted runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners).

The reusable release inputs and Windows x64/net11 unsigned-nuget artifact remain unchanged. No additional artifact uploads are introduced.
