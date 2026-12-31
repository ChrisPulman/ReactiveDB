# Installed release package verification

BuildDeploy verifies the signed artifact on net10.0 and net11.0 before NuGet publication, including verify-only runs. Each consumer restores into a fresh isolated package cache, compares the installed nupkg SHA-256 with the supplied artifact, publishes with Native AOT and warnings as errors, and runs the smoke executable. After a successful run, each job summary records the verified artifact's SHA-256 alongside the versions and NuGet SHA-512 hashes from that consumer's restore, including transitive packages.

For an older release source revision, BuildDeploy takes the verifier from the workflow revision and the smoke source from the selected release revision. Locally, append the matching `samples/Smoke` directory as the fourth argument when verifying an older package.

To verify an existing local package without repacking:

```powershell
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
dotnet run --file scripts/TestPackageConsumer.cs -- net11.0 C:/packages/ReactiveDB.1.0.0.nupkg 1.0.0
```

The existing single-framework argument still packs the already-built library for development verification. Signature verification remains a preceding release job.

Use `0.1.0-alpha.1` as the released comparison point for all [15 package APIs](api-compatibility.md#compare-every-shipping-package) and the [core storage rollback drill](legacy-persistence-fixtures.md#released-package-rollback-acceptance). Both use the pinned author-signed GitHub asset for the core package; the API comparison obtains the other 14 packages from NuGet.org. The installation test above checks the specific artifact supplied to it. Historical signing evidence is in [Releases](Releases.md#published-artifact-evidence).
