# Installed release package verification

BuildDeploy verifies the signed artifact on net10.0 and net11.0 before NuGet publication, including verify-only runs. Each consumer restores into a fresh isolated package cache, compares the installed nupkg SHA-256 with the supplied artifact, publishes with Native AOT and warnings as errors, and runs the smoke executable. After a successful run, each job summary records the verified artifact's SHA-256 alongside the versions and NuGet SHA-512 hashes from that consumer's restore, including transitive packages.

For an older release source revision, BuildDeploy takes the verifier from the workflow revision and the smoke source from the selected release revision. Locally, append the matching `samples/Smoke` directory as the fourth argument when verifying an older package.

To verify an existing local package without repacking:

```powershell
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
dotnet run --file scripts/TestPackageConsumer.cs -- net11.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

The existing single-framework argument still packs the already-built library for development verification. Signature verification remains a preceding release job.

The published [0.0.1-alpha.2](https://github.com/ChrisPulman/ReactiveDB/releases/tag/v0.0.1-alpha.2) package was checked on Windows x64 against its tagged smoke source (`06bc86d20a3695b4cdb8e140435011d5e8835d51`). The package and embedded assembly signatures, signing timestamps, and both PDB identities passed verification. Both .NET 10 and .NET 11 Native AOT consumers restored and ran against package SHA-256 `887523B527A727510D15CED3B982CFD03516DF45FBBECC1FB91174B9E6FA3270`. This is evidence for an already-published artifact, not a rehearsal of the current release workflow.
