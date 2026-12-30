# Installed release package verification

BuildDeploy verifies the signed artifact on net10.0 and net11.0 before NuGet publication, including verify-only runs. Each consumer restores into a fresh isolated package cache, compares the installed nupkg SHA-256 with the supplied artifact, publishes with Native AOT and warnings as errors, and runs the smoke executable. After a successful run, each job summary records the verified artifact's SHA-256 alongside the versions and NuGet SHA-512 hashes from that consumer's restore, including transitive packages.

For an older release source revision, BuildDeploy takes the verifier from the workflow revision and the smoke source from the selected release revision. Locally, append the matching `samples/Smoke` directory as the fourth argument when verifying an older package.

To verify an existing local package without repacking:

```powershell
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
dotnet run --file scripts/TestPackageConsumer.cs -- net11.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

The existing single-framework argument still packs the already-built library for development verification. Signature verification remains a preceding release job.

For released storage verification, use [0.1.0-alpha.1](https://github.com/ChrisPulman/ReactiveDB/releases/tag/v0.1.0-alpha.1) from `e2ba77553d26f0ef0dbebae0baf7ff8e910a38ef`. The [rollback drill](legacy-persistence-fixtures.md#released-package-rollback-acceptance) requires a verified package digest before capture. Once pinned, it restores the exact NuGet.org package in a new cache and checks its SHA-256 before publishing the consumer. NuGet.org countersigns the archive, so the GitHub asset has a different digest. See [Releases](Releases.md#verifying-a-published-release) for signature and symbol verification.
