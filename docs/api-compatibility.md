# Local package API compatibility

With the .NET 11 SDK and .NET 10/11 targeting packs installed, run:

```text
dotnet run --file scripts/CheckApi.cs -- path/to/ReactiveDB.old.nupkg path/to/ReactiveDB.new.nupkg
```

The first file is the baseline and the second is the candidate. Both must be local
NuGet packages with matching package IDs and assemblies for both `net10.0` and
`net11.0` under `lib` or `ref`. Paths containing spaces are supported when quoted.
The script works from any directory when invoked with its absolute source path.

The script restores Microsoft.DotNet.ApiCompat.Tool at the exact version in
`.config/dotnet-tools.json` and runs its package baseline validator. No global tool
is installed and the ReactiveDB runtime has no dependency on the tool. Initial
restore needs access to the configured NuGet feeds; subsequent restores can use
the local package cache. A restore failure fails the check.

Exit code zero means the tool accepted the comparison. Input errors return 2;
tool restore and compatibility failures preserve the tool's nonzero exit code.
Diagnostics pass directly through to the console. No suppressions are generated,
supplied, or accepted as script arguments. Additive APIs are allowed; baseline
validation does not use strict equality mode. Package validation also checks
compatible assets within each package. Missing framework contracts fail before
the tool runs.

This checks the metadata compatibility rules implemented by the pinned tool,
including removed public members. It does not prove behavioral, SQL, storage,
performance, serialization, source overload-resolution, native ABI, or trimming
compatibility. A successful comparison is evidence for these two supplied
artifacts, not a release approval. Dependency resolution failures must be fixed
in the inputs or environment rather than suppressed. Updating the tool version
requires reviewing and rerunning the fixture test.

Run the independent TUnit integration fixture under the same build throttle used
for repository verification:

```text
dotnet run --file scripts/TestCheckApi.cs -- --maximum-parallel-tests 1
```

It builds genuine local multi-target package versions, accepts an added method,
and verifies rejection when an existing method is removed only on .NET 10 and
then only on .NET 11, requiring the tool's removed-member diagnostic in each case.
It also checks malformed archives, missing files, and argument failures. Fixtures
are created in a temporary directory and deleted after the test. No packages are
published and no release workflows are modified.

The [Verify workflow](../.github/workflows/verify.yml) runs this fixture once per
pull request in the Windows .NET 11 lane. A separate pull-request gate resolves
the most recently published, non-draft GitHub release (including prereleases),
downloads that exact version from nuget.org, and compares both framework
contracts with the locally packed candidate. Missing releases, artifacts or
frameworks fail the gate; it never falls back to an older release.

## Released package comparison evidence

A manual comparison was run on 2026-12-18 against the latest published release:

| Input | Details |
| --- | --- |
| Baseline | `ReactiveDB` `0.0.1-alpha.3` from `https://api.nuget.org/v3-flatcontainer/reactivedb/0.0.1-alpha.3/reactivedb.0.0.1-alpha.3.nupkg`, listed and published 2026-12-18 |
| Baseline digest | SHA-512 (Base64) `4WU2Ti2iYzXILfPP/orvlHImvG2f4pQ50MLK7KU/x/7+m1jJIdAgdk6TkBcPISmMOkWJjOwA8qsEvmncA14BMg==`, matching the nuget.org catalog `packageHash`; SHA-256 `EE896AD2DD6899F56B82FD8410DA4977F5EE4557EA41B0D3D820ED617E5AB114` |
| Baseline contracts | `lib/net10.0/ReactiveDB.dll` and `lib/net11.0/ReactiveDB.dll` |
| Candidate | `main` at `b746f7484bd3576e24c72c5ce091a96ee3f2427d`, packed with .NET SDK 11.0.100 using `dotnet pack src/ReactiveDB/ReactiveDB.csproj -c Release -warnaserror -p:ContinuousIntegrationBuild=true` |
| Candidate assemblies | SHA-256 `net10.0` `1B38466882DBD00B69EFF793C795E9799E094FC56471638CB77642074EA5DC8D`, `net11.0` `21BD97859BC23915F5A0AAF96F9EC0B2286CA69022822A3CE10DB00CF9FAA81F`; identical across two packs, although the `.nupkg` archive bytes differ |
| Tool | `Microsoft.DotNet.ApiCompat.Tool` `11.0.101` from `.config/dotnet-tools.json` |

`dotnet run --file scripts/CheckApi.cs -- <0.0.1-alpha.3.nupkg> <candidate.nupkg>`
exited with code 0 and reported no breaking changes. Swapping the arguments also
reported none, consistent with the source diff from tag `v0.0.1-alpha.3` touching
no public declarations. No suppressions were used.

This historical evidence covers one released baseline at one commit. The CI
gate records the release version used for each new comparison. The limits listed
above still apply: a compatible package is not evidence of full API stability.

The command and baseline direction follow Microsoft's
[ApiCompat CLI documentation](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/global-tool)
and [package validation overview](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/package-validation/overview).

## Compile documented C# examples

After building the solution in Release, run the same package-based checks as
the verification workflow:

```text
dotnet run --file scripts/VerifyDocumentedExamples.cs -- net10.0
dotnet run --file scripts/VerifyDocumentedExamples.cs -- net11.0
```

The verifier packs the Release assemblies into a temporary local feed. It
compiles every C# fenced block in the root README and top-level `docs/*.md` in
console apps with implicit usings, nullable analysis, AOT
compatibility analyzers, and warnings as errors. Each app references the exact
local ReactiveDB package, not the source project. The check compiles examples
without running them; the separate Native AOT smoke consumer publishes and runs
a packaged application.

Prefer complete examples with explicit package namespace imports. In a multipart
example, use `csharp example: <name>` for its first fence and
`csharp continue: <name>` for subsequent fences in the same document. The
verifier appends them in document order and maps compiler diagnostics back to
each original fence. Unknown continuation names and duplicate roots fail instead
of silently excluding code.
