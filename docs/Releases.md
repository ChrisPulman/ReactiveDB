# Releasing ReactiveDB

Use **Actions → BuildDeploy → Run workflow** on the default branch. Pushes and pull requests only run verification.

## Verification-only rehearsal

For every rehearsal, explicitly check **verifyOnly** (`true`) before dispatching. It defaults to `false`: leaving it unchecked or omitting it allows publication if verification passes. A rehearsal uses the real Certum service and requires access to the **release** environment.

Choose **bump** and **channel**. The workflow increments the highest stable `vX.Y.Z` tag, starting at `0.0.0` if none exists. For example, **major** on a new repository selects `1.0.0`. Select **none** for stable or **alpha**, **beta** or **rc** for a numbered prerelease. Prerelease counters are independent for each version and channel.

Set **sourceRef** to the full 40-character SHA of the reviewed source commit. The workflow ref (`main` below) selects the workflow and its release tools, not the source to build. This example rehearses a patch release candidate; replace the example SHA with the full SHA you reviewed:

```sh
echo '{"verifyOnly":true,"bump":"patch","channel":"rc","sourceRef":"b746f7484bd3576e24c72c5ce091a96ee3f2427d"}' |
  gh workflow run BuildDeploy.yml --repo ChrisPulman/ReactiveDB --ref main --json
```

Record the run URL and confirm all of the following in that same run:

- The run succeeded, and the `version` job summary records the expected source SHA and calculated version. The `build` matrix, `sign`, `verify-signatures`, and both `verify-installed-package` jobs (`net10.0` and `net11.0`) succeeded.
- The `signed-nuget` Actions artifact contains `ReactiveDB.<version>.nupkg` and `ReactiveDB.<version>.snupkg`. Record both SHA-256 checksums from the `verify-signatures` summary. The install summaries record the signed package hash and restored dependency inventory.
- Both `publish-nuget` and `create-release` are **skipped** despite the successful prerequisite jobs. The Actions artifact is not a NuGet publication. This run did not publish to NuGet, create a GitHub release or tag, or reserve the version. Skipped publishing jobs on a failed or cancelled run do not count as a successful rehearsal.

For an intentional publication, dispatch again with **verifyOnly** unchecked (`false`) and set **sourceRef** to the rehearsal's full SHA to build the same source. The version is calculated again from current tags; review the new run's checksums, since it signs a new package.

The release runs the Windows, Linux and macOS checks for both target frameworks. It packs the tested Windows build once. Before signing, it checks that both package manifests name the resolved source commit, each archive contains exactly the expected framework binaries or symbols, and the library package declares the same public dependencies and version ranges as the restored library project for each framework. SafeSign uses one Certum session to sign the embedded DLLs and then the NuGet package. Windows checks the package signature, certificate fingerprint, Authenticode timestamps and package identity. It also checks that each portable PDB in the `.snupkg` matches the debug identity of the corresponding signed DLL. Signature verification downloads the unsigned artifact from the build job, not the signing job, and compares it with the signed output. The `.snupkg` must be byte-identical, and the package may only add `.signature.p7s`. Every other entry, including `ReactiveDB.nuspec`, must be unchanged. Each DLL may only differ by its PE checksum, certificate directory, zero alignment padding and the Authenticode signature appended at the end. The `.snupkg` follows the standard unsigned symbol publishing path.

## Release configuration

- The **release** environment controls signing and NuGet publication. Restrict access to trusted release operators.
- Signing uses `CERTUM_USER_ID` and `CERTUM_OTP_URI`. The public SHA-256 certificate fingerprint in `BuildDeploy.yml` matches AppLocalisation. Update it when rotating the certificate.
- NuGet trusted publishing uses `NUGET_USER` and GitHub OIDC. The NuGet.org policy must match owner `ChrisPulman`, repository `ReactiveDB`, workflow `BuildDeploy.yml` and environment `release`.
- After NuGet accepts both uploads, the workflow creates the GitHub release at the tested SHA and attaches both files. If a run stops after one upload, check NuGet before retrying. A published version cannot be overwritten.

## Running release checks locally

Use the .NET 11 SDK from the repository root. These checks run independently of signing and publishing.

- `dotnet run --file scripts/ReleaseVersion.cs` reads local Git tags and HEAD. Set `BUMP` and `CHANNEL` as above. Set `GITHUB_OUTPUT` and `GITHUB_STEP_SUMMARY` to disposable output file paths. The script appends the version and commit details without creating tags.
- On Windows with the x64 Windows SDK SignTool installed, place the signed package and matching symbols in `packages/` and the unsigned build artifacts in `unsigned-packages/`. Set `VERSION` to the package version and `CERTUM_CERT_FINGERPRINT` to the public SHA-256 fingerprint in the workflow. Run `dotnet run --file scripts/VerifySignatures.cs`. A missing timestamp, unexpected signer, invalid signature, missing or mismatched symbols, incomplete package, or any change from the unsigned artifacts other than signatures fails verification.
- `dotnet run --file scripts/TestReleaseProvenance.cs` checks that fixture packages signed like SafeSign pass and modified metadata, files, symbols and images fail. It needs no certificate.

The release workflow takes these checks from the workflow commit, even when the selected source commit predates the scripts.
