# Reading Arrow dictionaries

The managed IPC readers decode top-level dictionary fields into the same CLR values as plain fields. No external runtime is required. Use the API matching the input framing and the desired result.

| Input | Rows | Managed batches |
| --- | --- | --- |
| Readable IPC stream | `ReadStreamAsync` | `ReadBatchesAsync` |
| Readable, seekable IPC file | `ReadFileAsync` | `ReadFileBatchesAsync` |

```csharp
using ReactiveDB;

await using var source = File.OpenRead("readings.arrow");
await foreach (var batch in ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None))
{
    for (var row = 0; row < batch.Length; row++)
    {
        Console.WriteLine(batch.GetValue(row, 0));
    }
}
```

Each enumeration owns its dictionary state and leaves the source open. The row and batch APIs read signed and unsigned 8-, 16-, 32- and 64-bit indices. Omitted index types default to signed 32-bit integers. Fields may share a dictionary when their logical value types agree. Each field can have a different index width. A null index produces null even if the dictionary has not yet arrived. A valid index can also select a null dictionary entry.

## Updates and ownership

For a stream, a base dictionary containing `red` and `green` maps indices `1, 0` to `green, red`. A delta adding `blue` makes index `2` valid. A subsequent replacement containing only `yellow` maps index `0` to `yellow`. Previously returned batches keep their original values.

File dictionaries are assembled in footer order before reading record blocks. Files support a single base per identifier followed by deltas. Replacements are invalid. See the [Arrow IPC specification](https://arrow.apache.org/docs/format/Columnar.html#ipc-file-format).

[Batch slices](ArrowManagedBatch.md) share decoded storage. Binary values from row dictionaries and `GetValue` are caller-owned copies. The default writers emit plain columns and do not preserve input dictionary encoding. To rebuild dictionaries for selected columns, use the [dictionary writing APIs](ArrowDictionaryWriting.md). They assign values in first-occurrence order for each selected column and emit later additions as deltas.

## Validation and resource use

Each identifier retains up to 16,777,216 values including deltas. This is a per-dictionary value limit. Memory also depends on the number of active identifiers, variable-width payloads and retained batches. The [IPC framing limits](arrow-ipc-stream.md#validation-and-limits) apply separately to each message.

Missing bases, incompatible value types, unknown identifiers, truncated buffers and invalid indices raise `FormatException`. Index diagnostics identify the zero-based record batch, field and row. Invalid file replacements identify the zero-based dictionary block and ID.
