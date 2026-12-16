# Releasing ReactiveDB

Run **Actions → BuildDeploy → Run workflow** from the default branch. Pushes and pull requests only run verification.

1. Leave **verifyOnly** checked for a rehearsal. This uses the real Certum service and uploads signed artifacts. It does not publish, create tags or reserve a version.
2. Choose **bump** and **channel**. The workflow increments the highest stable `vX.Y.Z` tag, starting at `0.0.0` if none exists. For example, **major** on a new repository selects `1.0.0`. Select **none** for stable or **alpha**, **beta** or **rc** for a numbered prerelease. Prerelease counters are independent for each version and channel.
3. Leave **sourceRef** empty for the selected workflow commit or specify a reviewed branch, tag or SHA. The run summary records the resolved SHA and version.
4. Review the signed package and symbols in the **signed-nuget** artifact. For publication, dispatch again with **verifyOnly** unchecked. Specify the rehearsal SHA to build the same source. The version is calculated again from current tags.

The release runs the Windows, Linux and macOS checks for both target frameworks. It packs the tested Windows build once. SafeSign uses one Certum session to sign the embedded DLLs and then the NuGet package. Windows checks the package signature, certificate fingerprint, Authenticode timestamps, package identity and both symbol paths. The separate `.snupkg` contains portable PDBs and follows the standard unsigned symbol publishing path.

## Release configuration

- The **release** environment controls signing and NuGet publication. Restrict access to trusted release operators.
- Signing uses `CERTUM_USER_ID` and `CERTUM_OTP_URI`. The public SHA-256 certificate fingerprint in `BuildDeploy.yml` matches AppLocalisation. Update it when rotating the certificate.
- NuGet trusted publishing uses `NUGET_USER` and GitHub OIDC. The NuGet.org policy must match owner `ChrisPulman`, repository `ReactiveDB`, workflow `BuildDeploy.yml` and environment `release`.
- After NuGet accepts both uploads, the workflow creates the GitHub release at the tested SHA and attaches both files. If a run stops after one upload, check NuGet before retrying. A published version cannot be overwritten.
