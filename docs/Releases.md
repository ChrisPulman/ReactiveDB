# Releasing ReactiveDB

Use **Actions → BuildDeploy → Run workflow** on the default branch. Pushes and pull requests only run verification.

Each release uses one version for all 15 packages under `src`. The package IDs are `ReactiveDB`, `ReactiveDB.Relational`, `ReactiveDB.Avro`, `ReactiveDB.Http`, `ReactiveDB.Excel`, `ReactiveDB.Orc`, `ReactiveDB.DeltaLake`, `ReactiveDB.Iceberg`, `ReactiveDB.MySql`, `ReactiveDB.PostgreSql`, `ReactiveDB.Sqlite`, `ReactiveDB.SqlServer`, `ReactiveDB.Paged`, `ReactiveDB.Browser` and `ReactiveDB.Sync`. Each package has a `.nupkg` and a `.snupkg`, giving 30 archives in the release.

Before building, the version job checks the selected commit’s tracked C# projects under `src` and the solution independently against `scripts/ReleasePackages.cs`. When adding a library, include it in `ReactiveDB.slnx` and add its package ID and dependencies to the catalog in publication order. Pull requests run the same inventory checks using a trial patch candidate version. The sign, NuGet publish and GitHub release jobs each check their own download against the full catalog and list the filenames in the run summary. A missing, empty or unexpected archive stops that job before it signs, uploads or tags anything.

## Verification-only rehearsal

For every rehearsal, explicitly check **verifyOnly** (`true`) before dispatching. It defaults to `false`. Leaving it unchecked or omitting it allows publication if verification passes. A rehearsal uses the real Certum service and requires access to the **release** environment.

Choose **bump** and **channel**. The workflow increments the highest stable `vX.Y.Z` tag, starting at `0.0.0` if none exists. For example, **major** on a new repository selects `1.0.0`. Select **none** for stable or **alpha**, **beta** or **rc** for a numbered prerelease. Prerelease counters are independent for each version and channel.

Set **sourceRef** to the full 40-character SHA of the reviewed source commit. The workflow ref (`main` below) selects the workflow and its release tools. This example rehearses a patch release candidate. Replace the example SHA with the full SHA you reviewed.

```sh
echo '{"verifyOnly":true,"bump":"patch","channel":"rc","sourceRef":"b746f7484bd3576e24c72c5ce091a96ee3f2427d"}' |
  gh workflow run BuildDeploy.yml --repo ChrisPulman/ReactiveDB --ref main --json
```

Record the run URL and confirm all of the following in that same run.

- The run succeeded, and the `version` job summary records the expected source SHA and calculated version. The `build` matrix, all six `build-ui / Application` jobs, `sign-macos`, `sign`, the four `Verify application` jobs, `verify-signatures`, and both `verify-installed-package` jobs (`net10.0` and `net11.0`) succeeded.
- The `sign-macos` job summary shows the expected [kind of macOS signature](#macos-signing).
- The `signed-nuget` Actions artifact contains all 15 `.nupkg` and 15 `.snupkg` files at the calculated version. Record all 30 SHA-256 checksums from the `verify-signatures` summary. The install summaries record the core package hash and restored dependency inventory. Each installed archive is compared with its signed input.
- The `signed-ui` artifact contains the eight application files that [Desktop application](#desktop-application) lists, and the six `ui-symbols-<rid>` artifacts exist.
- Both `publish-nuget` and `create-release` are **skipped** after the successful prerequisite jobs. The rehearsal does not publish to NuGet, create a GitHub release or tag, or reserve the version. Skipped publishing jobs on a failed or cancelled run do not count as a successful rehearsal.

For an intentional publication, dispatch again with **verifyOnly** unchecked (`false`) and set **sourceRef** to the rehearsal's full SHA to build the same source. The version is calculated again from current tags. Review the new run's checksums because it signs new packages.

The release runs the Windows, Linux and macOS checks for both target frameworks and packs the tested Windows build. Before signing, it validates all 30 archives, their source commit, expected binaries and symbols, and dependency groups against the restored projects. SafeSign signs each package and its two framework DLLs with Certum. Windows verifies each package signature, certificate fingerprint, Authenticode timestamps, package identity and matching portable PDBs. Signature verification compares each signed output with the unsigned artifact from the build job. Each `.snupkg` must be byte-identical. The package may add `.signature.p7s` and each DLL may differ only in its PE checksum, certificate directory, zero alignment padding and appended Authenticode signature. Other entries remain unchanged. Symbols follow the standard unsigned symbol publishing path.

For each target framework, an isolated consumer restores all 15 signed packages into an empty package cache, verifies their hashes, publishes with Native AOT and runs the smoke checks. The run records the restored dependency inventory.

## Desktop application

Every run also builds ReactiveDB.UI with Native AOT from the same source commit and with the same version. A release has these files:

| File | Content |
| --- | --- |
| `ReactiveDB.UI-<version>-win-x64.zip`, `-win-arm64.zip` | Folder `ReactiveDB/` |
| `ReactiveDB.UI-<version>-linux-x64.tar.gz`, `-linux-arm64.tar.gz` | Folder `ReactiveDB/` with executable permissions |
| `ReactiveDB.UI-<version>-osx-x64.tar.gz`, `-osx-arm64.tar.gz` | Folder `ReactiveDB.app/` with executable permissions |
| `ReactiveDB.UI-<version>-manifest.json` | Name, size and SHA-256 of each archive |
| `ReactiveDB.UI-<version>-manifest.json.p7s` | Detached signature over the exact bytes of the manifest |

The jobs work in this order:

1. `build-ui` compiles each package on a runner of its own system and processor, lays it out with `PackageUi.cs`, creates the archive and starts the application from it for 20 seconds. It has no signing secrets. Pull requests that change the application or its release files run `build-ui.yml` for `linux-x64`, `win-x64`, `osx-x64` and `osx-arm64`.
2. `sign-macos` creates the final macOS archives. With the Apple secrets it signs and notarises them, without them it passes the ad-hoc archives on. See [macOS signing](#macos-signing).
3. `sign` signs every `.exe` and `.dll` of the Windows packages that has no signature. A file with a signature of its publisher stays as it is. The job then writes the final archives, the manifest and its signature. All of this uses one Certum sign-in. It starts 65 seconds after the packages were signed, because Certum accepts a one-time code only once.
4. `verify-ui` compares the signed files with the archives of `build-ui` and `sign-macos` on Windows, Linux and macOS, checks the manifest and its signature, and starts the released application once more. Windows checks the Authenticode signature, the timestamp of every program and library, the pinned certificate of those that the release signed, and the version and commit of the application. Linux repeats the check of the manifest signature with OpenSSL. macOS checks that both released bundles have the kind of signature that `sign-macos` chose, on both processors.
5. `publish-nuget` and `create-release` wait for `verify-ui`. The release stays a draft until all files are attached: first the packages and archives, then the manifest and last its signature. If the job fails, run it again. It replaces the draft and never changes a published release.

The updater asks for `releases/latest`, which GitHub answers only with stable releases. Users do not get prereleases as updates.

### Manifest signature

The signature is CMS `SignedData` in DER, without the content, with SHA-256, the Certum certificate, its intermediate certificate and an RFC 3161 timestamp in the attribute `1.2.840.113549.1.9.16.2.14`. The root certificate is not included, as usual. Check a download with OpenSSL and the root list of the .NET SDK:

```sh
openssl cms -verify -binary -inform DER -in ReactiveDB.UI-1.0.0-manifest.json.p7s \
  -content ReactiveDB.UI-1.0.0-manifest.json -purpose any -signer signer.pem -out /dev/null \
  -CAfile "$(dirname "$(readlink -f "$(which dotnet)")")/sdk/$(dotnet --version)/trustedroots/codesignctl.pem"
openssl x509 -in signer.pem -noout -fingerprint -sha256
```

The leaf fingerprint must match the release pin in `BuildDeploy.yml`. Rotate that pin when replacing the certificate. Installed applications check the [publisher identity, issuing CA and trust anchors](ReactiveDBUI.md#release-trust). A change to any of those requires planning a trust update before switching certificates.

### Kept files

`signed-ui` and `ui-symbols-<rid>` stay available for 90 days, also after a verification-only run. GitHub does not allow a longer time for public repositories. Released files stay with the release. Debug symbols are not released, so download those of a release before the 90 days end if you want to analyze crashes later.

### Oldest supported systems

| System | Minimum | Reason |
| --- | --- | --- |
| Linux | glibc 2.28, for example RHEL 8, Debian 10 or Ubuntu 20.04 | The packages are compiled in an AlmaLinux 8 container, and the build fails when a file needs a newer C library. Alpine Linux is not supported. |
| macOS | 14 | Default of Native AOT in .NET 11 |

### macOS signing

The job `sign-macos` chooses the signature from the secrets in the **release** environment. There is no other setting.

| Apple secrets | Result |
| --- | --- |
| None | The bundles keep the ad-hoc signature, which Apple silicon requires to run a program. The job summary says so. Gatekeeper blocks a copy that was downloaded with a browser until the user allows it in the system settings. |
| Only some | The job fails and names the missing secrets. |
| All five | The bundles are signed with the Developer ID certificate and notarised. Any error stops the release. The workflow never falls back to the ad-hoc signature. |

The secrets are:

- `APPLE_CERTIFICATE_P12` and `APPLE_CERTIFICATE_PASSWORD`: the exported certificate with its key, in Base64, and its password
- `APPLE_API_KEY_P8`, `APPLE_API_KEY_ID` and `APPLE_API_ISSUER_ID`: the unchanged text of an App Store Connect API key for the notary service, its ID and the ID of its issuer

With all secrets, `SignMacUi.cs` signs the libraries and then the bundle with the hardened runtime and a timestamp, sends both bundles to Apple and attaches the tickets. `ArchiveUi.cs` then creates the archives again. The certificate is only in a temporary keychain, which is deleted after signing and once more at the end of the job, also after an error. Each secret reaches only the step that uses it. The job runs release tools of the workflow commit and never starts the application.

`VerifyMacUi.cs` checks the final archives in this job and the released ones in `verify-ui`. It requires the expected kind of signature for the bundle and for each program and library. With Apple signing it also requires the team of the certificate, the hardened runtime, the timestamp, the attached ticket, and that `codesign` and `spctl` accept the bundle as notarised. It compares executable bytes after removing signatures from temporary copies. With no Apple secrets the entire archive must match the build byte for byte.

#### Entitlements

The application has no entitlements, and the check fails if it gets one.

- `com.apple.security.cs.allow-jit` and `allow-unsigned-executable-memory` are for programs that create code while they run. Native AOT compiles everything before. For delegates that native code calls, the macOS runtime of .NET 11 maps signed pages of the program again instead of writing new code.
- `com.apple.security.cs.disable-library-validation` is for libraries of other publishers. All libraries in the bundle get the signature of the same team, and all others belong to macOS.
- Network and file access need entitlements only in the App Sandbox, which the application does not use.

If a later version loads plug-ins or creates code at run time, the start in `verify-ui` can fail. Then add only the entitlement that the crash report names.

#### Switch Apple signing on

1. Join the [Apple Developer Program](https://developer.apple.com/programs/). Only the account holder can create a Developer ID certificate.
2. Create the certificate on a Mac. In Keychain Access, choose **Certificate Assistant → Request a Certificate From a Certificate Authority**, enter your email address and save the request to disk. On [Certificates](https://developer.apple.com/account/resources/certificates/list), add a **Developer ID Application** certificate with the **G2 Sub-CA** and upload the request. Download the certificate and open it, so that Keychain Access stores it beside its key.
3. In Keychain Access, open **My Certificates**, select only this **Developer ID Application** certificate, and export it as a `.p12` file with a strong password. Keep a copy in a safe place, because Apple limits the number of these certificates.
4. In [App Store Connect](https://appstoreconnect.apple.com/access/integrations/api), open **Users and Access → Integrations → App Store Connect API → Team Keys** and create a key with the **Developer** role. An individual key does not work, because it has no issuer. Download the `.p8` file, which Apple offers only once, and note the key ID and the issuer ID.
5. In the repository, open **Settings → Environments → release**. Restrict deployments to the protected default branch and configure required reviewers. Under **Environment secrets**, use **Add environment secret** for each name below, or run these commands on the Mac after signing in to GitHub CLI. Use the password from step 3 and the two IDs from step 4 at the prompts. Substitute your exported filenames. Do not start a release before the last secret exists.

   ```sh
   repo=ChrisPulman/ReactiveDB
   base64 -i DeveloperID.p12 | gh secret set APPLE_CERTIFICATE_P12 --env release --repo "$repo"
   gh secret set APPLE_CERTIFICATE_PASSWORD --env release --repo "$repo"
   gh secret set APPLE_API_KEY_P8 --env release --repo "$repo" < AuthKey_XXXXXXXXXX.p8
   gh secret set APPLE_API_KEY_ID --env release --repo "$repo"
   gh secret set APPLE_API_ISSUER_ID --env release --repo "$repo"
   ```

6. Delete the exported files from the disk, except for your safe copy.
7. Make the first run with **verifyOnly**, as [Verification-only rehearsal](#verification-only-rehearsal) describes. The first submission of a new team can take Apple much longer than the usual minutes. The job waits 60 minutes for each bundle. If the time ends, run the failed jobs again later.
8. Confirm that the `sign-macos` summary shows **Developer ID** and your team, and that both macOS jobs of `Verify application` succeeded.
9. Download `signed-ui` with a browser on a Mac, open the package for its processor and start the application. macOS must ask only whether to open an application from the internet. No workflow can test this dialog.

To switch Apple signing off again, delete all five secrets. When the certificate expires, replace its two secrets. Released versions stay valid because of their timestamp.

#### Updates

The ticket is the ordinary file `Contents/CodeResources`, and the signatures are inside the programs and in `Contents/_CodeSignature`. The archive and the updater therefore keep them. Neither keeps extended attributes, and none are needed: `VerifyMacUi.cs` checks a bundle that was extracted without them.

The updater exchanges the whole bundle on a writable volume that supports atomic exchange. It keeps the inventory and transaction files beside the app. On the first confirmed update it saves the old bundle beside the new one. See [installation and recovery](ReactiveDBUI.md#installation-and-recovery).

Both Mac pull request lanes use a stable test version so that the updater registers. They stage a distinct ad-hoc signed installation, replace it with the packaged archive on APFS, run `codesign --verify --strict --deep`, and require the desktop to confirm startup and launch again. Stable release verification repeats this with the final archives. Choose **channel → none** and **verifyOnly → true** to rehearse that path. Prereleases only exercise ordinary startup because they disable the updater. These checks do not simulate a browser download, quarantine or a power failure.

## Release configuration

- The **release** environment controls signing and NuGet publication. Restrict access to trusted release operators.
- Signing the packages and the application uses `CERTUM_USER_ID` and `CERTUM_OTP_URI`. Only the `sign` job reads them. The five optional Apple secrets belong to `sign-macos`. If the environment requires a reviewer, the jobs `sign-macos`, `sign` and `publish-nuget` each wait for an approval. The public SHA-256 certificate fingerprint in `BuildDeploy.yml` matches AppLocalisation. Update it when rotating the certificate.
- NuGet trusted publishing uses `NUGET_USER` and GitHub OIDC. The NuGet.org policy must match owner `ChrisPulman`, repository `ReactiveDB`, workflow `BuildDeploy.yml` and environment `release`. Ensure the trusted publisher and account have publishing permissions for every one of the 15 package IDs before dispatch.
- The workflow publishes dependencies before dependent packages and publishes their symbols. After all uploads succeed, it creates a draft of the GitHub release for the tested SHA, attaches the packages, the symbols and the application files, and then publishes it. Publication can fail partway through the set. Check every package and symbol upload on NuGet before deciding how to recover. A published version cannot be overwritten.

## Running release checks locally

Use the .NET 11 SDK from the repository root. These checks run independently of signing and publishing.

- `dotnet run --file scripts/ReleaseVersion.cs` reads local Git tags and HEAD. Set `BUMP` and `CHANNEL` as above. Set `GITHUB_OUTPUT` and `GITHUB_STEP_SUMMARY` to disposable output file paths. The script appends the version and commit details without creating tags.
- `scripts/ReleasePackages.cs` defines the package catalog. `ReleaseVersion.cs` checks the selected solution against that catalog before the build starts. Each library must appear exactly once under `src/<package ID>/<package ID>.csproj`. `ReleasePackagesTests` checks solution membership, exact package IDs and publication order and rejects missing, unexpected, empty and mixed-version artifacts. Run `dotnet run --file scripts/VerifyOptionalPackages.cs` to compare the catalog with source projects.
- Run `dotnet run --file scripts/VerifyReleaseOutputs.cs -- <directory> <version> <source-sha>` to validate the full release set before signing.
- On Windows with the x64 Windows SDK SignTool installed, place all signed packages and matching symbols in `packages/` and the unsigned build artifacts in `unsigned-packages/`. Set `VERSION` to the package version and `CERTUM_CERT_FINGERPRINT` to the public SHA-256 fingerprint in the workflow. Run `dotnet run --file scripts/VerifySignatures.cs`. A missing timestamp, unexpected signer, invalid signature, missing or mismatched symbols, incomplete package, or unexpected change from the unsigned artifacts fails verification.
- `dotnet run --file scripts/TestUiRelease.cs` packs, signs and verifies a small application with test certificates and a local timestamp service. Changed, missing and unexpected files, a wrong certificate, a missing timestamp and a missing intermediate certificate must fail. It also checks the choice of the macOS signature with fake values. It needs OpenSSL and no secrets. Pull requests that change the release tools run it in `UiRelease.yml`.
- `dotnet run --file scripts/VerifyUiRelease.cs -- <version> <source-sha> <unsigned directory> <signed directory>` repeats the checks for downloaded artifacts. Put the archives of the four `unsigned-ui-<rid>` artifacts and of `final-ui-macos` into one directory and set `CERTUM_CERT_FINGERPRINT`.
- On a Mac, `dotnet run --file scripts/VerifyMacUi.cs -- <version> <adhoc-ui directory> <signed directory> ad-hoc` repeats the check of the macOS signatures. Use `developer-id <team>` instead of `ad-hoc` for a release with Apple signing.
- `dotnet run --file scripts/TestReleaseProvenance.cs` checks that fixture packages signed like SafeSign pass and modified metadata, files, symbols and images fail. It needs no certificate.

The release workflow takes these checks from the workflow commit, even when the selected source commit predates the scripts.

## Verifying a published release

`VerifyPublishedRelease.cs` verifies the historical `ReactiveDB` core package and its symbols. The evidence below applies to that package alone.

On Windows x64, install the .NET 10 and 11 SDKs, the Native AOT C++ build tools, and Windows SDK SignTool. Use a full clone of the repository, with the published tags available locally (`git fetch origin --tags`). The verifier resolves the public GitHub tag and uses its commit's project and smoke sources without checking out or rebuilding the library.

For [ReactiveDB 0.0.1-alpha.3 on NuGet.org](https://www.nuget.org/packages/ReactiveDB/0.0.1-alpha.3), run from the repository root in PowerShell:

```powershell
dotnet run --file scripts\VerifyPublishedRelease.cs -- `
  0.0.1-alpha.3 `
  EE896AD2DD6899F56B82FD8410DA4977F5EE4557EA41B0D3D820ED617E5AB114 `
  B2987C90EFE9CA11924919394F2E256FD6F502D8A37D5547E7BAF3DB74BC9039 `
  B306DD8211C841AE0E98FFF3AFEDDDD4B0930FAF6259CF1BD513F04496694590 `
  1F4B311D9ACC115C8DC8018B5A49E00FCE6DA8E2855F9F014CA6F34570BC482D
```

In order, the pins are SHA-256 digests of the **NuGet.org** `.nupkg`, the `.snupkg`, the Certum author certificate, and the NuGet.org repository certificate. For a different version, use independently recorded pins for that version; do not generate the expected pins from the download being checked. NuGet.org serves the symbol archive through its Gallery's `api/v2/symbolpackage` download, not the v3 flat container. NuGet.org countersigns the `.nupkg`, so its archive hash differs from the author-signed `.nupkg` attached to the GitHub release.

The verifier requires trusted and timestamped NuGet author and NuGet.org repository signatures, then verifies Authenticode and the matching portable PDB for each DLL. It checks both nuspecs against the public tag commit and checks the library's dependency groups against the restore graph of that tagged project. For each target it then restores into an empty package cache, verifies the restored archive's SHA-256 against the pinned download, publishes the tagged smoke consumer as Native AOT, and runs it. The output lists the resolved Native AOT runtime pack and version, plus package versions and NuGet SHA-512 hashes for both frameworks. This is a restore-derived inventory, not a separately published or signed SBOM.

### Published artifact evidence

| Version | Tagged commit | NuGet.org `.nupkg` SHA-256 | `.snupkg` SHA-256 |
| --- | --- | --- | --- |
| `0.0.1-alpha.1` | `e8a5a86f470cbc977c039f917d93fa814cb0b001` | `B80212BEFD46C24C47E4AE732BF8D4A1C384C1F9424445D49FE20460F564E711` | `3A5757C2998145A7559CA09B243444AD8E08FA184AE5847AD22684AC3DB7CBD8` |
| `0.0.1-alpha.2` | `06bc86d20a3695b4cdb8e140435011d5e8835d51` | `029BBC41148613B716BCF05428BC8119A675719D8C33E7651689764A398FE36C` | `48DF6832F5F38895FB075ADC2D101DAA444CD6901A7FF87F1125BE998EB73050` |
| `0.0.1-alpha.3` | `9dbc531bfd4b72ef3284d6e1eec6310920b8fa46` | `EE896AD2DD6899F56B82FD8410DA4977F5EE4557EA41B0D3D820ED617E5AB114` | `B2987C90EFE9CA11924919394F2E256FD6F502D8A37D5547E7BAF3DB74BC9039` |

All three versions passed the verifier, including the exact-package Native AOT install and smoke run on both `net10.0` and `net11.0`. In all three, the author and DLL signer is `Open Source Developer Christopher Mark Pulman` (Certum); the repository countersigner is `NuGet.org Repository by Microsoft`.

For `alpha.3`, the UTC timestamps are `2026-12-18T12:18:51Z` (author), `2026-12-18T12:23:32Z` (repository), `2026-12-18T12:18:48Z` (`net10.0` DLL), and `2026-12-18T12:18:49Z` (`net11.0` DLL). Both `alpha.3` dependency groups declare `ReactiveUI.Primitives` and `ReactiveUI.Primitives.Async` at `11.1.0` and `ZstdSharp.Port` at `0.9.1`. Both restores resolved those versions and `ReactiveUI.Disposables`, `ReactiveUI.Primitives.Core` and `ReactiveUI.Primitives.Async.Core` at `11.1.0`, in addition to the SDK-specific linker and AOT compiler packages. The first two alphas did not depend on `ZstdSharp.Port`.

These alphas predate the workflow's signed-to-unsigned comparison from [#572](https://github.com/ChrisPulman/ReactiveDB/pull/572). Checking their public artifacts does not reconstruct the build's unsigned packages or prove the current pre-publication gate ran.

### Pre-publication rehearsal evidence

[Run 50411319455](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50411319455) rehearsed `0.0.1-alpha.4` with `verifyOnly: true` at source `ead7187007f8620f2df1f06ff59c5607ab34ada1`, which includes [#572](https://github.com/ChrisPulman/ReactiveDB/pull/572). All 12 build lanes passed. The Windows `net11.0` packaging lane validated both nuspecs, the release commit and the dependency groups against the library restore. Both groups declared the same three dependencies and versions recorded for `alpha.3` above. Certum signing and the [signature and provenance gate](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50411319455/job/155552741189) passed.

The downloaded `signed-nuget` and `unsigned-nuget` artifacts also passed the local replay. It confirmed the symbol archive was unchanged, both PDBs matched their signed DLLs, and the package differed from the validated build only by the permitted signature changes.

| Rehearsal artifact | SHA-256 |
| --- | --- |
| Signed `ReactiveDB.0.0.1-alpha.4.nupkg` | `9B2A3A0A5ED357D15E23177DD1FA6858E5381FA8105420A33F1AA6AEF012C0C7` |
| `ReactiveDB.0.0.1-alpha.4.snupkg` (identical in both artifacts) | `2D572111A8E4E59589CDA2413AA2B2B0856E93C3C1CCCECA19BF77BE72DC4C32` |
| Validated unsigned `ReactiveDB.0.0.1-alpha.4.nupkg` | `F4067FD8A22E8502078A83DB904B43550A02B8D7C4E60ACF16A98DFC0CEF6BF5` |

The package and both DLLs were signed by `Open Source Developer Christopher Mark Pulman` (Certum SHA-256 fingerprint `B306DD8211C841AE0E98FFF3AFEDDDD4B0930FAF6259CF1BD513F04496694590`). Their verified UTC timestamps are `2026-12-19T00:07:22Z` (package), `2026-12-19T00:07:18Z` (`net10.0` DLL), and `2026-12-19T00:07:20Z` (`net11.0` DLL). The rehearsal package has no NuGet.org countersignature because it was not uploaded.

The [net10.0](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50411319455/job/155553325735) and [net11.0](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50411319455/job/155553325747) jobs each installed this exact signed `.nupkg` into an empty package cache, checked the restored SHA-256, published and ran the Native AOT consumer, and recorded a restore inventory. Both `publish-nuget` and `create-release` were skipped.

[Run 50325889536](https://github.com/ChrisPulman/ReactiveDB/actions/runs/50325889536) rehearsed `0.0.1-alpha.4` at source `c7de8acf6ef3aaa85afe2b6be596d4f5af8bf2b5`. All 12 build lanes, Certum signing, signature verification, and both exact signed-package Native AOT install jobs succeeded. `publish-nuget` and `create-release` were skipped. The current signature verifier was also replayed locally against this run's downloaded `signed-nuget` and `unsigned-nuget` artifacts and accepted the signed-to-unsigned comparison. The signed package SHA-256 was `E245E13CA0BF3BC72DFA75CFB3273C3C9D3EB620A0121E75E9AAC95EB51DB06D`. This replay is separate from the workflow run that produced those artifacts.
