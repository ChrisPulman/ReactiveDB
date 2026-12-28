# Export managed Arrow batches with a byte limit

Use `ArrowIpc.ExportBatchesAsync` when a consumer needs a complete Arrow IPC stream per message. Pass a [managed batch or slice](ArrowManagedBatch.md) and choose limits for rows and encoded bytes. Each `ArrowExportBatch` exposes the number of rows in `RowCount` and the standalone stream in `Memory`. The stream includes its own schema and end marker. For a single continuous stream, use `ArrowIpc.WriteStreamAsync` instead of concatenating messages.

Leased exports retain the source managed batch's `LargeBinary`, `LargeUtf8` and `FixedSizeBinary` IPC layouts, including a fixed width of zero. These fields are read as `byte[]`, `string` and `byte[]`, respectively. Null remains distinct from an empty value. Large layouts use 64-bit IPC offsets but remain subject to existing managed allocation and indexing limits. Writes based on a schema of .NET `Type` values use ordinary `Binary` for `byte[]` and `Utf8` for `string`.

## Send one message at a time

This example sends each message through a callback that finishes reading the bytes before it returns. The caller owns the input stream.

```csharp
using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

await using var source = File.OpenRead("readings.arrows");
var sequence = 0;
var sent = await SendAsync(source, async (bytes, cancellation) =>
{
    await using var file = File.Create($"message-{sequence++}.arrows");
    await file.WriteAsync(bytes, cancellation);
}, CancellationToken.None);
Console.WriteLine(sent);

static async Task<long> SendAsync(
    Stream input,
    Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> sendMessage,
    CancellationToken token)
{
    long rows = 0;
    await foreach (var batch in ArrowIpc.ReadBatchesAsync(input, token))
    {
        await foreach (var part in ArrowIpc.ExportBatchesAsync(
            batch, 1024, 1024 * 1024, MemoryPool<byte>.Shared, token))
        {
            using (part)
            {
                await sendMessage(part.Memory, token);
                rows += part.RowCount;
            }
        }
    }

    return rows;
}
```

The exporter waits for the last handle to the current message to be disposed before producing another. This keeps a slow sender from accumulating queued messages. **Release all handles before awaiting the next message on the same consumer.** Collecting the handles into a list can stall enumeration.

## Keep bytes after enumeration ends

A lease is a disposable handle to pooled memory. Call `Retain()` to give another consumer a separate handle to the same bytes. This example returns the first message, which may contain only part of the source batch. The caller must dispose the returned handle.

```csharp
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var token = CancellationToken.None;
await using var source = File.OpenRead("readings.arrows");
await foreach (var batch in ArrowIpc.ReadBatchesAsync(source, token))
{
    using var saved = await KeepFirstAsync(batch, token);
    await using var destination = File.Create("first.arrows");
    await destination.WriteAsync(saved.Memory, token);
    break;
}

static async Task<ArrowExportBatch> KeepFirstAsync(
    ArrowManagedBatch batch, CancellationToken token)
{
    await using var messages = ArrowIpc.ExportBatchesAsync(
        batch, 1024, 1024 * 1024, MemoryPool<byte>.Shared, token)
        .GetAsyncEnumerator(token);

    if (!await messages.MoveNextAsync())
    {
        throw new InvalidDataException("Expected an Arrow IPC message.");
    }

    using var first = messages.Current;
    return first.Retain();
}
```

Disposing a handle twice is safe. Reading `Memory` or calling `Retain()` on a disposed handle throws `ObjectDisposedException`. Copying the `ReadOnlyMemory<byte>` value does not extend its lifetime. Keep a live handle for the entire read, including asynchronous writes. The final disposal returns the buffer to the pool. Keep any custom pool alive until all its leases have been released.

## Limits and cancellation

- Both limits must be positive. A null batch or pool throws `ArgumentNullException`. Invalid limits throw `ArgumentOutOfRangeException` when calling the method.
- Each message contains at most `min(maxRows, 4096)` rows in source order. An empty window produces one message with its schema and zero rows.
- `maxBytes` includes framing, metadata, padding and encoded values. It bounds the visible message length. The source batch, temporary encoding storage and extra capacity rented by the pool consume additional memory.
- If a single row or the empty stream cannot fit, enumeration throws `InvalidDataException`. Earlier messages may already have reached the receiver. Account for them before retrying with a larger limit.
- Cancellation can interrupt enumeration while it waits for a lease. Cancellation and early exit leave already delivered handles valid. Dispose them even if the send fails or the token is cancelled.

## Allocation comparison

`ArrowExportBenchmarks` encodes the same prepared sensor batch through a new memory stream and through a leased output. Each row has an integer sequence and a 32-byte reading, with every third reading null. The lease budget equals the full encoded stream length. Setup checks the byte count for both paths. Timed operations include disposal.

| Rows | Fresh memory stream | Leased output |
| ---: | ---: | ---: |
| 128 | 33.82 KiB | 20.74 KiB |
| 4,096 | 641.35 KiB | 172.35 KiB |

These are managed allocations per operation from a short in-process BenchmarkDotNet run on Windows x64 with .NET 10, two warmups and eight measured iterations. They exclude input decoding. The pool can reuse previously allocated storage, so these figures do not measure peak resident memory or the encoded byte budget.
