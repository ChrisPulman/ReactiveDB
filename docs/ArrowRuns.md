# Arrow IPC run-end encoding

`ArrowNestedType.RunEndEncoded(value, runEndBitWidth)` declares a run-end encoded field whose logical values have the supplied nested type. The run-end width must be a signed 16-, 32-, or 64-bit integer. The default is 32 bits.

Reference the ReactiveDB project or package from a console application to run this complete example:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var schema = new Dictionary<string, ArrowNestedType>
{
    ["status"] = ArrowNestedType.RunEndEncoded(
        ArrowNestedType.Scalar(typeof(string)), runEndBitWidth: 16),
};

await using var stream = new MemoryStream();
await ArrowIpc.WriteNestedStreamAsync(Rows(), schema, stream, CancellationToken.None);
stream.Position = 0;

await foreach (var row in ArrowIpc.ReadStreamAsync(stream, CancellationToken.None))
{
    Console.WriteLine(row["status"] ?? "(null)");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
{
    await Task.Yield();
    foreach (var value in new string?[] { "ready", "ready", null, null, "busy" })
    {
        yield return new Dictionary<string, object?> { ["status"] = value };
    }
}
```

The writer groups adjacent equal values into runs, including adjacent nulls. Nested values use structural equality, and floating-point values are compared by their bit patterns. In this example the five logical rows form three runs. Reads return the original logical rows, so callers work with ordinary values and nulls rather than run ends. The writer builds runs independently in each record batch of up to 4,096 rows; a run does not cross a batch boundary.

The value descriptor can itself describe a nested type, and a run-end encoded descriptor can occur within another nested type. Use the normal representations for those values, such as `object?[]` for lists and `Dictionary<string, object?>` for structs; see [Arrow nested values](ArrowNested.md).

Set `ArrowReadLimits` when reading data whose size is not known in advance. For a run-end encoded field the cell budget charges each logical row and two cells per physical run (its run end and value), plus cells for any descendants of nested values. The reader also limits extra copies of mutable run data to 256 MiB per batch.
