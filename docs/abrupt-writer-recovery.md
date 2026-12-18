# Abrupt writer recovery drill

[`scripts/AbruptWriterRecovery.cs`](../scripts/AbruptWriterRecovery.cs) is a standalone managed C# drill. It checks that ReactiveDB recovers correctly when its own disposable writer process is terminated abruptly. It does not change any product code or durability contract. It is separate from the [orderly backup and restore drill](recovery-drill.md).

Run it from the repository root with a .NET 11 SDK and the target runtime installed:

```sh
dotnet run --file scripts/AbruptWriterRecovery.cs -p:TargetFramework=net10.0 -p:TreatWarningsAsErrors=true
dotnet run --file scripts/AbruptWriterRecovery.cs -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true
```

The drill also runs as a Native AOT executable, for example `dotnet publish scripts/AbruptWriterRecovery.cs -r win-x64 -o <output> -p:TargetFramework=net11.0 -p:PublishAot=true -p:TreatWarningsAsErrors=true`, followed by `<output>/AbruptWriterRecovery`.

## What it does

The supervisor creates a new directory with `Directory.CreateTempSubdirectory("reactivedb-abrupt-writer-")` and works only inside it. It writes and checkpoints one baseline row. It then runs two interruptions, each against a writer child that the supervisor starts itself from its own executable. Writer mode accepts one private argument and runs only with redirected standard streams and the working directory set to a drill directory containing the drill database. Other arguments print usage and exit with code 2.

1. **After acknowledgement.** The child inserts a second row. When `DatabaseFile.WriteAsync` returns, the child writes `ack <version>` and holds the database open. The supervisor kills the child, waits for it to exit, and then requires both `DatabaseIntegrity.CheckAsync` and a normal reopen to recover exactly the acknowledged version and the two rows.
2. **Before publication.** The child tries to insert a third row. Rows use the drill's source-generated `JsonSerializerContext`, which registers a converter. When the converter serializes the third row's value for the journal payload, it writes `serializing-unacknowledged-row` and blocks before the entry can be published. After the supervisor kills the child and waits for it to exit, the integrity check and reopen must return the previously acknowledged version and rows. No third row may be recovered.

The handshake is deterministic. The supervisor kills the child only after reading the child's signal line from the redirected pipe. It uses the `Process` object it started, so it never looks up or guesses a PID. Waits for signals and exits are bounded to 30 seconds. On Windows, the supervisor may briefly see the database lease as unavailable after the process exits; it retries only that sharing violation, at 20 ms intervals within the same deadline. A held child exits when the supervisor closes its standard input. If the supervisor dies, the child cannot remain open indefinitely.

A successful run prints two `PASS` lines and removes its directory. A missing signal, an unexpected recovery result or a cleanup failure exits with a nonzero code. If the supervisor cannot confirm that the child exited and released the lease, it leaves the directory in place and reports its path.

## Process kill is not power loss

Killing a process stops only that process. The operating system, file system, and storage device keep running and can still flush cached writes. A passing drill shows that recovery works after an abrupt **process** exit on the host where it ran. It is not evidence of durability after power loss, OS crashes, or storage-device failure. It does not qualify any storage stack as stable storage. Those scenarios need physical power-cut or fault-injecting storage testing, and this drill does not do that.

The drill has no hook between the file writer's flush and its rename, so it cannot stop there deterministically. Watching for a temporary file would race publication. The in-process [`CompletedStagingIsNotPublication`](../tests/ReactiveDB.Tests/FileStagingCancellationTests.cs) test covers cancellation after staging and before publication by using an internal seam. Interruption after publication but before acknowledgement is not covered.

## Related test-suite probes

The test suite has child-process probes as well. Run them with `dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f <tfm> -- --treenode-filter '/*/*/ProcessRecovery*/*'` after a Release build. They terminate a writer while its transaction callback is still running. They also cover repeated interruption cycles and normal completion.
