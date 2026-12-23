# Indexed Avro reads

`ReactiveDB.Avro` can index an Avro object container and read selected blocks or record ranges from the same unchanged file. Import `ReactiveDB` and use a readable, seekable stream. All streams remain caller-owned and open.

`AvroFile.ReadIndexAsync(source[, cancellationToken])` returns a `Task<AvroFileIndex>`. It reads from file offset zero, validates the header, writer schema and codec, and scans the block framing through the end of the file. It checks block counts, encoded sizes and synchronization markers while skipping encoded payloads. An empty container with a valid header has an empty index. On successful completion the source is positioned at the end of the file.

`AvroFileIndex` exposes `Codec`, the JSON `WriterSchema`, the original file `Length`, `RecordCount` and read-only `Blocks`. Each `AvroBlock` reports absolute zero-based `Offset` of its count prefix, `PayloadOffset`, encoded `PayloadLength`, zero-based `FirstRecord` and `RecordCount`. These describe container blocks, not decoded byte positions.

Use `ReadBlockAsync(source, index, blockIndex[, cancellationToken])` to enumerate a single block, or `ReadRangeAsync(source, index, firstRecord, recordCount[, cancellationToken])` to enumerate a contiguous range. Both return `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. A range can start within a block and span blocks. A zero-length range at the end of the file is valid. Only relevant blocks are sought. `ReadBlockLogicalAsync(source, index, blockIndex, cancellationToken)` and `ReadRangeLogicalAsync(source, index, firstRecord, recordCount, cancellationToken)` apply the opt-in logical mappings described in [Avro interchange](AvroInterchange.md#opt-in-logical-types).

## Projecting columns

`ReadColumnsAsync(source, index, columns[, cancellationToken])` reads all records with only the requested top-level fields in each returned dictionary. `ReadRangeColumnsAsync(source, index, firstRecord, recordCount, columns[, cancellationToken])` applies the same projection to a contiguous range. `ReadColumnsLogicalAsync(source, index, columns, cancellationToken)` and `ReadRangeColumnsLogicalAsync(source, index, firstRecord, recordCount, columns, cancellationToken)` use the opt-in logical mappings. These APIs return the same asynchronous dictionary sequence as the other indexed readers.

Names are exact, ordinal and case-sensitive. Dictionary keys follow the requested order. The column list is copied at the call, so later changes to the caller's list do not change a scan. The list must contain at least one nonblank, unique name. A null list or name raises `ArgumentNullException` synchronously, and an empty list, blank name or duplicate raises `ArgumentException` synchronously. A name absent from the writer schema raises `ArgumentException` during enumeration, including for an empty range.

Projection omits unrequested fields from the result, but still validates their encoded values and the prefix records traversed to reach a range. Logical scans also validate the corresponding logical conversions. Relevant blocks are still decoded and buffered, and records after the requested range are not scanned. Existing block, schema, nesting and collection limits continue to apply.
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using ReactiveDB;

    public static class AvroIndexExample
    {
        public static async Task PrintAsync(CancellationToken cancellationToken)
        {
            await using var source = File.OpenRead("events.avro");
            AvroFileIndex index = await AvroFile.ReadIndexAsync(source, cancellationToken);
            Console.WriteLine($"{index.RecordCount} records in {index.Blocks.Count} blocks");

            long count = Math.Min(index.RecordCount, 10L);
            await foreach (var record in AvroFile.ReadRangeAsync(source, index, 0, count, cancellationToken))
            {
                foreach (var field in record)
                {
                    Console.WriteLine($"{field.Key}: {field.Value}");
                }
            }

            await foreach (var record in AvroFile.ReadRangeColumnsAsync(source, index, 0, count, ["id", "text"], cancellationToken))
            {
                Console.WriteLine($"{record["id"]}: {record["text"]}");
            }
        }
    }

The example expects top-level `id` and `text` fields and returns them in that order. It seeks on the same stream after building the index. For concurrent reads, use a separate seekable stream for each reader and ensure that each stream observes the same immutable file snapshot. Do not replace or modify the file while an index is in use.

## Validation and limits

Building an index does not decode record payloads, verify their contents or validate compressed-block checksums. An indexed read rechecks the file length and header sync marker, as well as the selected block count, size and trailing sync marker. The selected block is decoded under the usual codec and byte limits. Its full record payload size is verified when scanning reaches that block's end. If a range ends inside a block, the unrequested suffix is not scanned, so it is not fully validated. Stopping enumeration early has the same limitation. Unselected payloads are not validated.

The sync marker is a framing check, not authentication. Rechecking it and the file length cannot establish that a file is unchanged or trustworthy. Use an immutable snapshot and an application-appropriate integrity check when needed. As with any streaming read, malformed input, I/O failure or cancellation can occur after earlier records have been delivered. Stage results before publishing if an import must be atomic.

An index accepts at most 1,000,000 blocks. Encoded and decoded blocks are each limited to 64 MiB, and a block can contain at most 1,000,000 records. Zstandard decoding also limits its frame window to 64 MiB. Existing schema, nesting and collection limits apply to indexed reads as described in [Avro interchange](AvroInterchange.md). Index memory grows with the number of blocks, and each selected block is buffered for decoding.

Null source or index arguments raise `ArgumentNullException`. A source that is not readable and seekable raises `ArgumentException`. A negative or invalid block index or a range outside the indexed record count raises `ArgumentOutOfRangeException` at the call. Mismatched file or selected-block framing raises `InvalidDataException`. Malformed selected data or compressed payloads also fail, truncated input may raise `EndOfStreamException`, and invalid schema JSON may raise `JsonException`. Cancellation is supported for index construction and enumeration.
