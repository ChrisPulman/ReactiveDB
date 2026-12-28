# Delta Lake commit history

`ReactiveDB.DeltaLake` provides `DeltaLakeHistory.ReadAsync` for commit summaries and `ReadActionsAsync` for individual transaction-log actions. Both take an inclusive `firstVersion`, `lastVersion`, a caller-supplied resolver and a cancellation token. Versions must be nonnegative and ordered. The arguments are validated when the API is called. Each method returns an asynchronous sequence in ascending version order.

For each version, the resolver receives a table-relative path such as `_delta_log/00000000000000000012.json` and the cancellation token. It must open a fresh readable stream. The history reader disposes resolver-returned streams. Commit summaries are yielded only after their whole log has been processed and its stream disposed. Action enumeration can keep the current stream open between yields and disposes it when enumeration completes, fails or is stopped early.

The following example accepts a resolver from the host and inspects two versions. Its output contains counts and positions rather than opening paths from the log.

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class DeltaHistoryExample
{
    public static async Task InspectAsync(
        Func<string, CancellationToken, ValueTask<Stream>> resolve,
        CancellationToken token)
    {
        await foreach (DeltaLakeCommit commit in DeltaLakeHistory.ReadAsync(11, 12, resolve, token))
        {
            Console.WriteLine($"Version {commit.Version}, adds {commit.AddedFiles}, removes {commit.RemovedFiles}");
        }

        const int maximumLineBytes = 1024 * 1024;
        await foreach (DeltaLakeAction action in DeltaLakeHistory.ReadActionsAsync(11, 12, resolve, maximumLineBytes, token))
        {
            if (action.Name == "add")
            {
                Console.WriteLine($"Add in version {action.Version}, action {action.Ordinal}");
            }
        }
    }
}
```

## Commit summaries

`ReadAsync` yields one `DeltaLakeCommit` for each requested version. `Version` is the log version and `ActionCount` counts its actions. `AddedFiles`, `RemovedFiles` and `ChangeFiles` count `add`, `remove` and `cdc` actions respectively. One file action may represent many table rows.

An optional `commitInfo` action supplies the detached `Info` JSON object. Convenience properties expose string values `Operation`, `UserName`, `UserId`, `UserMetadata`, `EngineInfo` and `IsolationLevel`, signed 64-bit values `Timestamp`, `InCommitTimestamp` and `ReadVersion`, the Boolean `IsBlindAppend`, and object values `OperationParameters` and `OperationMetrics`. A missing property or one with an unexpected JSON type is returned as null. `commitInfo` itself may be absent.

## Actions

`ReadActionsAsync` yields each `DeltaLakeAction` in file order with its `Version`, zero-based per-version `Ordinal`, action `Name` and detached `Value` JSON object. Unknown action names are retained. For `add`, `remove` and `cdc`, the optional `Path` and `DataChange` convenience properties expose correctly typed fields, otherwise they are null. Captured JSON remains usable after enumeration and stream disposal. For duplicate fields inside a payload, convenience properties follow `JsonElement.TryGetProperty` and use the last matching field.

These APIs describe commit metadata and log actions. They do not read data files, reconstruct table rows at a version or return change-data rows. Use [Delta Lake snapshot reading](DeltaLakePartitions.md) when the goal is to replay supported history into a snapshot and read active files. Reading row-level changes requires separate access to change data.

## Limits, errors and trust

The default maximum line length is `DeltaLakeHistory.DefaultMaximumLineBytes`, which is 16 MiB. Overloads taking `maximumLineBytes` before the cancellation token allow a positive custom limit. The limit counts line bytes including a carriage return and an initial UTF-8 BOM, but excludes the line feed. A BOM is removed only at the start of the stream. LF, CRLF and a final unterminated line are accepted. Whitespace-only lines are ignored. This per-line bound does not limit the number of versions or actions, resolver buffering, or memory retained by the caller.

An invalid version range or nonpositive line limit raises `ArgumentOutOfRangeException`, and a null resolver raises `ArgumentNullException`. An oversized line raises `InvalidDataException`. An empty commit, multiple `commitInfo` actions or a malformed action envelope raises `FormatException`. An envelope must contain exactly one nonblank action name with an object payload. Malformed JSON raises `JsonException`. Resolver, I/O and cancellation failures propagate. A later error can occur after earlier commits or actions have been returned, so stage results if all-or-nothing processing is required. The requested JSON log files must be available from the resolver. These APIs do not recover missing history from checkpoints.

Treat metadata, action contents and especially `Path` as untrusted. The resolver should enforce an application-owned table root and its own access, size and timeout policies. Validate paths, encoded components, symbolic links and redirects before any separate data-file access. Consider sensitive metadata and sanitize values before displaying or logging them.
