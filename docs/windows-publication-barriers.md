# Windows publication barrier probe (R07)

This is running-system evidence for [R07 (#326)](https://github.com/ChrisPulman/ReactiveDB/issues/326). The probe does not change ReactiveDB. `DatabaseFile` now uses the same `FlushFileBuffers` file barrier and the same directory open and flush, and fails closed when the directory cannot be opened or flushed; see [durability.md](durability.md).

## Reproduce

Use an **unelevated** Windows x64 PowerShell, the .NET 11 SDK (to target both runtimes), and the [Windows Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites) (including the Visual Studio C++ toolchain and Windows SDK). `TEMP` must resolve to a trusted, writable directory on a local fixed volume. To sample another filesystem, set `TEMP` for this shell to a directory you own on that volume before running. Do not elevate to get a different answer.

From the repository root, record the revision, SDK, token integrity level, and the complete output of each invocation:

```powershell
git rev-parse HEAD
dotnet --version
whoami /groups | Select-String 'S-1-16-'

foreach ($framework in 'net10.0', 'net11.0') {
    $out = Join-Path ([System.IO.Path]::GetTempPath()) "reactivedb-r07-$framework-$([guid]::NewGuid().ToString('N'))"
    dotnet publish .\scripts\WindowsPublicationBarrierProbe.cs -c Release -r win-x64 "-p:TargetFramework=$framework" -p:RestoreForce=true -o $out
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $framework" }
    & (Join-Path $out 'WindowsPublicationBarrierProbe.exe')
    if ($LASTEXITCODE -ne 0) { throw "Probe failed for $framework with exit code $LASTEXITCODE" }
}
```

The script enables Native AOT and treats warnings as errors. Run the published executable, not `dotnet run`. The probe prints the actual OS build, runtime, architecture and filesystem; it removes its own two data files and parent directory on normal exit. The build outputs stay in the two temporary publish directories for inspection.

## What the results mean

1. The probe creates a fresh scratch directory and stages known bytes with `CreateNew`. It calls `FlushFileBuffers` on the writable staged file before closing it. Then `MoveFileExW` publishes to a fresh name in the same directory with `MOVEFILE_WRITE_THROUGH` and without `MOVEFILE_COPY_ALLOWED`. It checks destination bytes and source absence.
2. The probe stages different bytes and tries the same move against the existing destination. No-replace must fail with `ERROR_FILE_EXISTS` (80) or `ERROR_ALREADY_EXISTS` (183); the probe prints and compares the original destination and staged bytes. An explicit `MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH` move then publishes the update. The probe checks the new destination bytes and source absence.
3. Immediately after replacement, the probe opens the parent directory (not the volume) with `CreateFileW`, `GENERIC_WRITE`, `OPEN_EXISTING`, `FILE_FLAG_BACKUP_SEMANTICS`, and read/write/delete sharing. If the open succeeds, it calls `FlushFileBuffers` on that handle. The probe reports the two results separately and prints the numeric last error on failure. An open failure means no directory flush was attempted; a flush failure means no directory barrier was demonstrated. A successful flush shows only that this call was accepted in that environment.

Exit `0` means the file operations and byte checks passed and the directory probe reported an outcome, **including** a rejected directory open or flush. Exit `1` means a setup, file-operation, or byte check failed; exit `2` means an unsupported invocation or drive type. Unexpected I/O exceptions also fail the process.

Microsoft documents `GENERIC_WRITE` for [FlushFileBuffers](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers) and `FILE_FLAG_BACKUP_SEMANTICS` for opening a directory with [CreateFileW](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-createfilew). The documented administrative volume flush is out of scope. The [MoveFileExW](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-movefileexw) documentation explicitly guarantees a flush for the copy-and-delete case under `MOVEFILE_WRITE_THROUGH`; it does not unambiguously specify a same-volume directory persistence guarantee. Neither successful calls nor immediate readback prove namespace persistence, power-loss durability, or atomicity under concurrent readers. No machine or VM is interrupted by this probe.

## Recorded result

On Windows build `10.0.26300`, x64, with a medium-integrity token (`S-1-16-8192`, Administrators group deny-only), the local fixed volume reported `NTFS`. The .NET 10.0.14 and .NET 11.0.0 Native AOT binaries (SDKs 10.0.403 and 11.0.100) both published with zero warnings and exited `0` with the same observations:

| Operation | Observed result |
|---|---|
| Staged-file `FlushFileBuffers` | Both calls succeeded. |
| Fresh same-volume `MoveFileExW` | Succeeded; destination contained `6F726967696E616C` (`original`), and the source name was absent. |
| Collision without replacement | Failed with `183` (`ERROR_ALREADY_EXISTS`); destination retained `6F726967696E616C`, and the stage retained `757064617465` (`update`). |
| Same-volume replacement | Succeeded; destination contained `757064617465`, and the source name was absent. |
| Parent directory `CreateFileW` and `FlushFileBuffers` | Both succeeded without elevation. This does not establish a namespace persistence guarantee. |
