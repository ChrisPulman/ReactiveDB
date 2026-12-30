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
pull request in the Windows .NET 11 lane.

## Compare every shipping package

Pack the solution into an empty directory after a Release build, then compare all
packages with their released versions:

```text
dotnet pack ReactiveDB.slnx -c Release --no-build -warnaserror -o <candidate-directory>
dotnet run --file scripts/CheckApi.cs -- --released <candidate-directory>
```

The packages come from the list in `scripts/ReleasePackages.cs`, which the release
workflow also uses. For each one the script finds the newest published, non-draft
GitHub release that contains the package, including prereleases. It downloads that
version from nuget.org into a new temporary directory. While nuget.org has not
indexed it, the script uses the release asset after checking its digest and signature.

- A package that no release contains is reported as `NO BASELINE` with its name. It is not counted as compared.
- A candidate package that is missing, a latest release without the core package, or a failed download fails the check.
- `--directories <baseline-directory> <candidate-directory>` does the same comparison with local files only.

The pull-request job for Ubuntu and .NET 11 runs this comparison. On 2026-12-29 it was
run on Windows x64 against `0.0.1-alpha.5`: 11 packages were compared without a breaking
change. `ReactiveDB.Http`, `ReactiveDB.Paged`, `ReactiveDB.Browser` and `ReactiveDB.Sync`
have no released version and were not compared.

## Released package comparison evidence

The [R13 matrix](api-review.md#nuget-baseline-and-results) records the
2026-12-28 run for all 15 libraries. For each package, substitute the lowercase
ID for `id` in the [NuGet flat container](https://api.nuget.org/v3/index.json)
path `https://api.nuget.org/v3-flatcontainer/id/0.0.1-alpha.5/id.0.0.1-alpha.5.nupkg`.
Save the response as `baseline.nupkg`. After a Release solution build, run
these commands for that ID with a separate output directory per project.

```text
dotnet pack src/<ID>/<ID>.csproj -c Release --no-build -warnaserror -o <output>
dotnet run --file scripts/CheckApi.cs -- baseline.nupkg <output>/<ID>.<candidate-version>.nupkg
```

All eleven available baselines passed with no suppressions. Four IDs lacked
alpha.5 packages. A missing baseline is not a compatibility pass.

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
