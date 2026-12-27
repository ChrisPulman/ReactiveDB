// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ReactiveDB;
using ReactiveDB.StorageExchange;

const int UsageError = 2;

const int FailureExit = 1;

const int WriteArgumentCount = 3;

const int ReadArgumentCount = 2;

// Strings are UTF-8 hex and doubles are IEEE-754 bit patterns so the comparison is exact on every runtime.
const string Expected = """
    amount=Decimal:13.3456;big=Int64:9223372036854775807;day=DateOnly:01/31/2026;flag=Boolean:True;id=Int32:1;label=String:616C7068612075706461746564;note=NULL;payload=Blob:\x00\xFF;ratio=Double:3FB999999999999A;stamp=DateTime:2026-01-31T23:59:59.1234560:Unspecified;tags=ReadOnlyCollection`1:[String:61,String:62,];
    amount=Decimal:0.0000;big=Int64:0;day=DateOnly:12/31/9999;flag=NULL;id=Int32:3;label=String:;note=String:6B657074;payload=NULL;ratio=Double:4004000000000000;stamp=DateTime:2000-02-29T12:00:00.0000000:Unspecified;tags=NULL;
    amount=Decimal:1.5000;big=Int64:42;day=DateOnly:02/29/2024;flag=Boolean:False;id=Int32:4;label=String:6A6F75726E616C;note=String:617070656E646564;payload=Blob:*;ratio=Double:8000000000000000;stamp=DateTime:2024-02-29T06:07:08.9000000:Unspecified;tags=ReadOnlyCollection`1:[String:7A,];
    sequence=Int64:2

    """;

// Typed rows as read back through the source-generated codec, then the same rows through their SQL bindings.
const string TypedExpected = """
    typed:Id=1;Sensor=String:6E6F7274682075706461746564;Value=Decimal:13.5;Ratio=Double:3FB999999999999A;At=DateTimeOffset:2026-01-31T23:59:59.1230000+05:30;Tags=String[]:[String:61,String:62,];
    typed:Id=3;Sensor=String:;Value=Decimal:0;Ratio=Double:8000000000000000;At=DateTimeOffset:2000-02-29T12:00:00.0000000-08:00;Tags=String[]:[String:78,];
    typed:Id=4;Sensor=String:6A6F75726E616C;Value=Decimal:1.25;Ratio=Double:7FEFFFFFFFFFFFFF;At=DateTimeOffset:2024-02-29T06:07:08.9000000+14:00;Tags=String[]:[String:7A,];
    sql:id=Int32:1;sensor=String:6E6F7274682075706461746564;value=Decimal:13.5;ratio=Double:3FB999999999999A;at=DateTimeOffset:2026-01-31T23:59:59.1230000+05:30;tags=String[]:[String:61,String:62,];
    sql:id=Int32:3;sensor=String:;value=Decimal:0;ratio=Double:8000000000000000;at=DateTimeOffset:2000-02-29T12:00:00.0000000-08:00;tags=String[]:[String:78,];
    sql:id=Int32:4;sensor=String:6A6F75726E616C;value=Decimal:1.25;ratio=Double:7FEFFFFFFFFFFFFF;at=DateTimeOffset:2024-02-29T06:07:08.9000000+14:00;tags=String[]:[String:7A,];

    """;

var token = CancellationToken.None;

if (args is not [var mode, var path, ..]
    || !((mode == "write" && args.Length == WriteArgumentCount && args[2] is "legacy" or "paged" or "format3") || (mode == "read" && args.Length == ReadArgumentCount)))
{
    await Console.Error.WriteLineAsync("Usage: ReactiveDB.StorageExchange write <path> <legacy|paged|format3> | read <path>").ConfigureAwait(false);
    return UsageError;
}

await Console.Out.WriteLineAsync($"runtime={RuntimeInformation.FrameworkDescription}").ConfigureAwait(false);

try
{
    var report = mode == "write"
        ? await WriteAsync(path, args[2], token).ConfigureAwait(false)
        : await ReadAsync(path, token).ConfigureAwait(false);
    await Console.Out.WriteLineAsync(report).ConfigureAwait(false);
    return 0;
}
catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException or FormatException)
{
    await Console.Error.WriteLineAsync($"FAIL: {error}").ConfigureAwait(false);
    return FailureExit;
}

// Seeds a checkpoint in the requested representation, then leaves committed journal segments after it.
static async Task<string> WriteAsync(string path, string format, CancellationToken token)
{
    if (File.Exists(path) || Directory.Exists($"{path}.wal"))
    {
        throw new IOException("The exchange destination must not exist.");
    }

    await using var database = await DatabaseFile.OpenAsync(path, ReadingTable.Schema, token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync(
        "CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR NOT NULL, amount DECIMAL(18,4), ratio DOUBLE, flag BOOLEAN, "
        + "big BIGINT, day DATE, stamp TIMESTAMP, payload BLOB, tags VARCHAR[], note VARCHAR)",
        token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("CREATE SEQUENCE ids", token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync(
        "INSERT INTO items VALUES "
        + "(1, 'alpha', 12.3456, 0.1, TRUE, 9223372036854775807, DATE '2026-01-31', TIMESTAMP '2026-01-31 23:59:59.123456', '\\x00\\xFF'::BLOB, ['a', 'b'], NULL), "
        + "(2, 'βeta ✓', -0.0001, -1.5e300, FALSE, -9223372036854775808, DATE '1970-01-01', TIMESTAMP '1970-01-01 00:00:00', ''::BLOB, [], 'removed by journal'), "
        + "(3, '', 0, 2.5, NULL, 0, DATE '9999-12-31', TIMESTAMP '2000-02-29 12:00:00', NULL, NULL, 'kept')",
        token).ConfigureAwait(false);
    _ = await database.ExecuteReturningAsync("SELECT nextval('ids') AS id", token).ConfigureAwait(false);
    if (format == "format3")
    {
        await database.CheckpointFormat3Async(token).ConfigureAwait(false);
    }

    _ = await database.WriteAsync(
        static async (transaction, cancellation) =>
        {
            const string seed = """
                [{"Id":1,"Sensor":"north","Value":12.5,"Ratio":0.1,"At":"2026-01-31T23:59:59.123+05:30","Tags":["a","b"]},
                 {"Id":2,"Sensor":"south \u2713","Value":-0.0001,"Ratio":null,"At":"1970-01-01T00:00:00+00:00","Tags":[]},
                 {"Id":3,"Sensor":"","Value":0,"Ratio":-0.0,"At":"2000-02-29T12:00:00-08:00","Tags":["x"]}]
                """;
            var rows = JsonSerializer.Deserialize(seed, ExchangeJsonContext.Default.ReadingArray)!;
            _ = await transaction.Create(ReadingTable.Definition).InsertAsync(rows, cancellation).ConfigureAwait(false);
        },
        token).ConfigureAwait(false);
    await CheckpointAsync(database, format, token).ConfigureAwait(false);

    var checkpointVersion = database.Current.Version;
    _ = await database.ExecuteSqlAsync(
        "INSERT INTO items VALUES (4, 'journal', 1.5, CAST('-0.0' AS DOUBLE), FALSE, 42, DATE '2024-02-29', TIMESTAMP '2024-02-29 06:07:08.9', '\\x2A'::BLOB, ['z'], 'appended')",
        token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("UPDATE items SET label = 'alpha updated', amount = amount + 1 WHERE id = 1", token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", token).ConfigureAwait(false);
    _ = await database.ExecuteReturningAsync("SELECT nextval('ids') AS id", token).ConfigureAwait(false);
    return await ObserveCommitAsync(database, checkpointVersion, token).ConfigureAwait(false);
}

static async Task<string> ObserveCommitAsync(DatabaseFile database, long checkpointVersion, CancellationToken token)
{
    const int TimeoutSeconds = 30;
    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
    deadline.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
    await using var subscription = database.WatchAsync(deadline.Token).GetAsyncEnumerator(token);
    if (!await subscription.MoveNextAsync().ConfigureAwait(false) || subscription.Current.Version != database.Current.Version)
    {
        throw new InvalidDataException("Missing initial subscription snapshot.");
    }

    var changed = subscription.MoveNextAsync().AsTask();
    _ = await database.WriteAsync(
        static async (transaction, cancellation) =>
        {
            var readings = transaction.Open(ReadingTable.Definition);
            const string journal = """[{"Id":4,"Sensor":"journal","Value":1.25,"Ratio":1.7976931348623157E+308,"At":"2024-02-29T06:07:08.9+14:00","Tags":["z"]}]""";
            _ = await readings.InsertAsync(JsonSerializer.Deserialize(journal, ExchangeJsonContext.Default.ReadingArray)!, cancellation).ConfigureAwait(false);
            _ = await readings.UpdateAsync(static row => row.Sensor == "north", static row => row with { Sensor = "north updated", Value = row.Value + 1 }, cancellation).ConfigureAwait(false);
            _ = await readings.DeleteAsync(static row => row.Ratio is null, cancellation).ConfigureAwait(false);
        },
        token).ConfigureAwait(false);
    if (!await changed.ConfigureAwait(false) || subscription.Current.Version != database.Current.Version)
    {
        throw new InvalidDataException("Missing committed subscription snapshot.");
    }

    var values = await ExchangeRendering.RenderAsync(subscription.Current, token).ConfigureAwait(false);
    var typed = await ExchangeRendering.RenderTypedAsync(subscription.Current, token).ConfigureAwait(false);
    return Report(database.Current.Version, checkpointVersion, values, typed);
}

static ValueTask CheckpointAsync(DatabaseFile database, string format, CancellationToken token) => format switch
{
    "format3" => database.CheckpointFormat3Async(token),
    "paged" => database.CheckpointPagedAsync(token),
    _ => database.CheckpointAsync(token),
};

// Verifies the offline integrity view and a full open without issuing writes.
static async Task<string> ReadAsync(string path, CancellationToken token)
{
    var checkedSnapshot = await DatabaseIntegrity.CheckAsync(path, ReadingTable.Schema, token).ConfigureAwait(false);
    var checkedValues = await ExchangeRendering.RenderAsync(checkedSnapshot, token).ConfigureAwait(false) + await ExchangeRendering.RenderTypedAsync(checkedSnapshot, token).ConfigureAwait(false);
    await using var database = await DatabaseFile.OpenAsync(path, ReadingTable.Schema, token).ConfigureAwait(false);
    var values = await ExchangeRendering.RenderAsync(database.Current, token).ConfigureAwait(false);
    var typed = await ExchangeRendering.RenderTypedAsync(database.Current, token).ConfigureAwait(false);
    if (checkedSnapshot.Version != database.Current.Version || !string.Equals(checkedValues, values + typed, StringComparison.Ordinal))
    {
        throw new InvalidDataException("Integrity check and open recovered different commits.");
    }

    return Report(database.Current.Version, null, values, typed);
}

static string Report(long version, long? checkpointVersion, string values, string typed)
{
    if (!string.Equals(values, Expected, StringComparison.Ordinal))
    {
        throw new InvalidDataException($"Recovered logical values differ from the expected exchange contents:\n{values}");
    }

    if (!string.Equals(typed, TypedExpected, StringComparison.Ordinal))
    {
        throw new InvalidDataException($"Recovered typed rows differ from the expected exchange contents:\n{typed}");
    }

    return $"version={version.ToString(CultureInfo.InvariantCulture)}\n"
        + (checkpointVersion is { } checkpoint ? $"checkpoint-version={checkpoint.ToString(CultureInfo.InvariantCulture)}\n" : string.Empty)
        + $"values-sha256={Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(values)))}\n"
        + $"typed-sha256={Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(typed)))}";
}
