# Arrow IPC maps and list views

`ArrowNestedType.Map(key, value)` describes an ordered sequence of key/value entries. Use `KeyValuePair<object, object?>[]` for each map value. Keys must be non-null and values may be null. The array preserves entry order and duplicate keys. A null map is distinct from an empty map.

`ArrowNestedType.ListView(element)` and `ArrowNestedType.LargeListView(element)` use `object?[]` for each non-null list, including empty lists and null elements. They differ in the width of the offsets and sizes used in IPC. The following complete console example writes and reads all three types. Reference the ReactiveDB project or package to run it.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var text = ArrowNestedType.Scalar(typeof(string));
var number = ArrowNestedType.Scalar(typeof(int));
var schema = new Dictionary<string, ArrowNestedType>
{
    ["attributes"] = ArrowNestedType.Map(text, text),
    ["samples"] = ArrowNestedType.ListView(number),
    ["history"] = ArrowNestedType.LargeListView(number),
};

await using var stream = new MemoryStream();
await ArrowIpc.WriteNestedStreamAsync(Rows(), schema, stream, CancellationToken.None);
stream.Position = 0;

await foreach (var row in ArrowIpc.ReadStreamAsync(stream, CancellationToken.None))
{
    var entries = (KeyValuePair<object, object?>[])row["attributes"]!;
    foreach (var entry in entries)
    {
        Console.WriteLine($"{entry.Key}: {entry.Value ?? "(null)"}");
    }

    var samples = (object?[])row["samples"]!;
    var history = (object?[])row["history"]!;
    Console.WriteLine($"Samples: {samples.Length}; history: {history.Length}");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
{
    await Task.Yield();
    yield return new Dictionary<string, object?>
    {
        ["attributes"] = new KeyValuePair<object, object?>[]
        {
            new("label", "first"),
            new("label", null),
        },
        ["samples"] = new object?[] { 10, null, 20 },
        ["history"] = new object?[] { 20, 30 },
    };
}
```

List-view input can reference overlapping ranges of a shared physical child array. Each visible list is materialized as its own `object?[]`. Changes to one returned list cannot affect another. Read limits charge both the physical child slots and the visible slots referenced by the views, including repeated references from overlapping ranges. Set `ArrowReadLimits` appropriately when reading data whose size is not known in advance.

A map with two scalar entries consumes seven cells. The map itself uses one, and each entry uses one struct slot, one key and one value. When re-exporting a managed batch, the writer preserves the source map’s sorted-key flag. New map schemas leave that flag unset.

Each list-view column can expose up to 16,777,216 slots per batch. The reader limits additional payload copies for overlapping or out-of-order ranges to 256 MiB per view column. This allowance counts binary bytes and references in copied collections. It is separate from the input byte limit.
