# Arrow IPC binary and UTF-8 views

`ArrowNestedType.BinaryView()` describes `byte[]` values and
`ArrowNestedType.Utf8View()` describes `string` values. Both allow nulls and
can be used as columns or inside nested descriptors. Null and empty values are
distinct. Reference the ReactiveDB project or package from a console application
to run this example:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var schema = new Dictionary<string, ArrowNestedType>
{
    ["bytes"] = ArrowNestedType.BinaryView(),
    ["label"] = ArrowNestedType.Utf8View(),
};

await using var stream = new MemoryStream();
await ArrowIpc.WriteNestedStreamAsync(Rows(), schema, stream, CancellationToken.None);
stream.Position = 0;

await foreach (var row in ArrowIpc.ReadStreamAsync(stream, CancellationToken.None))
{
    var bytes = (byte[]?)row["bytes"];
    var label = (string?)row["label"];
    Console.WriteLine($"{label ?? "(null)"}: {(bytes is null ? "(null)" : Convert.ToHexString(bytes))}");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
{
    await Task.Yield();
    yield return new Dictionary<string, object?>
    {
        ["bytes"] = new byte[] { 1, 2, 3 },
        ["label"] = "short",
    };
    yield return new Dictionary<string, object?>
    {
        ["bytes"] = new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 },
        ["label"] = "a longer label",
    };
    yield return new Dictionary<string, object?> { ["bytes"] = null, ["label"] = "" };
}
```

Values of up to 12 encoded bytes fit inside a 16-byte descriptor. Larger
values use an external buffer. The writer emits one payload buffer per view
column per batch. The reader accepts multiple buffers and verifies the
length, location and four-byte prefix of each external value.

All binary and UTF-8 views in one record batch share a 256 MiB logical
byte limit. Each reference counts separately, even when several descriptors
refer to the same bytes. The encoded body also has a 256 MiB limit including
descriptors and alignment. UTF-8 lengths count encoded bytes.

Flat columns support leased exports. Use managed stream or file exports
for [nested values](ArrowNested.md).
