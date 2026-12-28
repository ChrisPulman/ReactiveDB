# Extension codecs

An application can store its own value types in SQL columns of a `DatabaseFile`. A codec defines the text form, the stored bytes and an optional order of one type. Register codecs explicitly when you open the database. The library does not use reflection to find them, so they work with trimming and Native AOT.

```csharp
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
var directory = Directory.CreateTempSubdirectory("reactivedb-codec-");
var path = Path.Combine(directory.FullName, "weather.dbrx");
var codec = new TemperatureCodec();
var schema = new DatabaseSchema().RegisterCodec(codec);
await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
{
    await database.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY, t app_temperature)", token);
    await database.ExecuteSqlAsync("INSERT INTO readings VALUES (1, '21.5C')", token);
    await SqlParameters.Prepare("INSERT INTO readings VALUES (?, ?)")
        .Bind(2, codec.CreateValue(new Temperature(-40))).ExecuteAsync(database, token);
    await foreach (var row in database.Current.QuerySql("SELECT t FROM readings ORDER BY t", token))
    {
        Console.WriteLine(row["t"]);
    }
}

// Without the codec the database opens, and only reading the value fails.
await using (var database = await DatabaseFile.OpenAsync(path, new DatabaseSchema(), token))
{
    await foreach (var row in database.Current.QuerySql("SELECT id, t FROM readings WHERE id = 1", token))
    {
        try
        {
            Console.WriteLine(row["t"]);
        }
        catch (ExtensionCodecUnavailableException error)
        {
            Console.WriteLine($"{row["id"]}: {error.CodecName} version {error.StoredVersion}");
        }
    }
}

directory.Delete(recursive: true);

// Prints: -40C, 21.5C, 1: app_temperature version 1
internal sealed record Temperature(double Celsius);

internal sealed class TemperatureCodec() : ExtensionCodec<Temperature>("app_temperature", 1)
{
    protected override Comparison<Temperature>? Ordering =>
        static (left, right) => left.Celsius.CompareTo(right.Celsius);

    protected override Temperature Parse(string text) =>
        text.EndsWith('C') && double.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? new(value)
            : throw new FormatException("Expected a value such as 21.5C.");

    protected override string Format(Temperature value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value.Celsius:R}C");

    protected override byte[] Encode(Temperature value)
    {
        var payload = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleLittleEndian(payload, value.Celsius);
        return payload;
    }

    protected override Temperature Decode(ReadOnlySpan<byte> payload, int version) =>
        payload.Length == sizeof(double)
            ? new(BinaryPrimitives.ReadDoubleLittleEndian(payload))
            : throw new FormatException("Expected eight bytes.");
}
```

## Rules for a codec

- The name is also the SQL type name. It starts with `app_`, followed by ASCII letters, digits or underscores. Case is ignored.
- The version is positive. Increase it when `Encode` changes its format. `Decode` receives the stored version and must read every earlier version.
- Equal values must have equal bytes, and different values different bytes. SQL equality, grouping, `DISTINCT` and joins compare the bytes written by the current version.
- `Ordering` is optional. Without it, values are ordered by their encoded bytes.
- Decoded values must be immutable. Codecs must be thread-safe.
- `Parse` and `Decode` report invalid input with `FormatException`. `TRY_CAST` then returns NULL for text. For a stored payload, opening the database fails with `InvalidDataException`.

## SQL behavior

Text converts to the column type on `INSERT` and `UPDATE`. Comparisons need the same type on both sides, for example `t = CAST('21.5C' AS app_temperature)` or `t = app_temperature '21.5C'`. `CAST(t AS VARCHAR)` uses `Format`. Extension types also work in lists, arrays, structs, tuples, maps and unions, in defaults, checks and generated columns, and as parameters.

An extension type cannot be a primary key, a unique column or an index column, because a new codec version could change key equality. It cannot be stored in `VARIANT`. Query spill files do not support it, so an operator that must spill such values fails. Codecs apply to `DatabaseFile`. An in-memory `Database` and files opened with `ATTACH` have no codecs.

## Missing or older codecs

Each stored value contains the codec name, the payload version and the payload. When the codec is not registered, or its version is lower than the stored version:

- The database opens and the catalog shows the declared types.
- Queries that do not use the value work. Reading the value fails with `ExtensionCodecUnavailableException`, which names the codec, the stored version and the registered version. A query can return a row with such a column. The error then occurs when you read that column.
- Every use in an expression counts as reading, including `IS NULL`, sorting and grouping. A list, struct or other composite with an unavailable part cannot be read either. Set operations that rename or convert columns read all their columns.
- `UPDATE`, `MERGE`, `ALTER TABLE` and checkpoints keep the stored bytes of values that they do not assign. A change to a row fails if a `CHECK` constraint or a `NOT NULL` generated column needs the value.
- Defaults that need the codec fail when they are used.

A newer codec reads older values. A value keeps its stored version until a statement replaces it.

New declarations and casts require a registered codec, except for type names that the opened file already uses. Earlier library versions reject a file that uses extension types with an error. Files without extension types do not change.
