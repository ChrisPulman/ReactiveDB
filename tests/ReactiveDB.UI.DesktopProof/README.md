# Windows Native AOT updater proof

Run these standalone C# programs from the repository root on Windows x64 with the .NET 11 SDK, the .NET 10 runtime for the signer and the Native AOT build tools. The programs use `artifacts/update-desktop-proof` as a disposable workspace. Close the fixture application before rebuilding. `MakePackages.cs` resets the generated installation, releases, state and transaction directories.

## Build the proof tools

These are manual file-based programs, excluded from the solution and automated test projects. Build each entry point with warnings treated as errors before starting the proof:

```powershell
'Prepare', 'PatchFixture', 'MakePackages', 'MakeSigner', 'Serve', 'Observe', 'SelectRelease' | ForEach-Object {
    dotnet build "tests/ReactiveDB.UI.DesktopProof/$_.cs" -p:TreatWarningsAsErrors=true
    if ($LASTEXITCODE -ne 0) { throw "Proof tool build failed: $_" }
}
```

`SignerProgram.cs` is input to `MakeSigner.cs`, which copies it into the generated signer project. Build that project after running `MakeSigner.cs`:

```text
dotnet build artifacts/update-desktop-proof/signer/Signer.csproj -f net10.0 -warnaserror
```

## Prepare the application and start the server

Run the commands in order. Leave the last command running and open a second terminal for the remaining steps.

```text
dotnet run tests/ReactiveDB.UI.DesktopProof/Prepare.cs -- .
dotnet run tests/ReactiveDB.UI.DesktopProof/PatchFixture.cs
dotnet publish artifacts/update-desktop-proof/checkout/apps/ReactiveDB.UI/ReactiveDB.UI.csproj -f net11.0 -r win-x64 -c Release -p:Version=1.0.0 -p:InformationalVersion=1.0.0 -o artifacts/update-desktop-proof/fixture-published
dotnet run tests/ReactiveDB.UI.DesktopProof/MakePackages.cs
dotnet run tests/ReactiveDB.UI.DesktopProof/MakeSigner.cs
dotnet run --project artifacts/update-desktop-proof/signer/Signer.csproj -f net10.0 -- 2.0.0 artifacts/update-desktop-proof/release-2.0.0
dotnet run tests/ReactiveDB.UI.DesktopProof/Serve.cs
```

## Install version 2

1. Open `artifacts/update-desktop-proof/installation/ReactiveDB.UI.exe`. Create an unsaved query with disposable text.
2. Choose **Update**, wait for version 2 to finish downloading and choose **Install**.
3. Cancel the closing question and verify the original process and query remain open.
4. Choose **Install** again and discard the query. Verify a new process opens a window.
5. Run `dotnet run tests/ReactiveDB.UI.DesktopProof/Observe.cs -- installed 2.0.0`. Compare the installed executable SHA-256 with release 2 in `installed-evidence.txt`. Check both version files and verify the journal, ownership marker, backups and retired cache are gone.

## Recover from a failed version 3 launch

Create the signed release and enable the simulated startup failure.

```text
dotnet run --project artifacts/update-desktop-proof/signer/Signer.csproj -f net10.0 -- 3.0.0 artifacts/update-desktop-proof/release-3.0.0
```

In version 2, choose **Check for updates** and install version 3. Wait for the candidate process to exit. It stops after startup registration and before its first window opens. Capture the pending transaction and withdraw the failing release so the restored application won't immediately fetch it again.

```text
dotnet run tests/ReactiveDB.UI.DesktopProof/Observe.cs -- failed 3.0.0-pending
dotnet run tests/ReactiveDB.UI.DesktopProof/SelectRelease.cs -- 2.0.0
```

Verify the installed hash matches version 3 and the transaction contains `launched`. Open the installed executable again. After the recovery helper restarts the application, run `dotnet run tests/ReactiveDB.UI.DesktopProof/Observe.cs -- restored 2.0.0`. Verify the original version 2 hash and both version files, and check that the transaction has gone. Close the fixture and stop the server.

## Scope

The generated checkout redirects update requests to loopback and state to the disposable workspace. It skips file association registration. The signer generates keys in memory and passes a synthetic publisher and public root to the existing CMS and RFC 3161 verification path. The fixture uses offline test trust. Production keeps the GitHub endpoint, embedded Certum roots and online revocation checks.

The three packages use one Native AOT build. Each has a distinct PE overlay and a version file, so executable hashes change during replacement. Cached helpers fall back to the compiled version `1.0.0`. This exercises process and file replacement without testing binary compatibility between independent builds.

Ordinary Native AOT publishing emits SQL Client and System.Configuration trimming diagnostics. The proof leaves those warnings visible.
