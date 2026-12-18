# Installed release package verification

BuildDeploy verifies the signed artifact on net10.0 and net11.0 before NuGet publication, including verify-only runs. Each consumer restores into a fresh isolated package cache, compares the installed nupkg SHA-256 with the supplied artifact, publishes with Native AOT and warnings as errors, and runs the smoke executable. After a successful run, each job summary records the verified artifact's SHA-256 alongside the versions and NuGet SHA-512 hashes from that consumer's restore, including transitive packages.

To verify an existing local package without repacking:

```powershell
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
dotnet run --file scripts/TestPackageConsumer.cs -- net11.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

The existing single-framework argument still packs the already-built library for development verification. Signature verification remains a preceding release job.
