// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;

const int UsageError = 2;

const int FailureExit = 1;

const int WriteArgumentCount = 3;

const int ReadArgumentCount = 2;

const string Query = "SELECT * FROM items ORDER BY id";

const string SequenceQuery = "SELECT currval('ids') AS last";

// Strings are UTF-8 hex and doubles are IEEE-754 bit patterns so the comparison is exact on every runtime.
const string Expected = """
    amount=Decimal:13.3456;big=Int64:9223372036854775807;day=DateOnly:01/31/2026;flag=Boolean:True;id=Int32:1;label=String:616C7068612075706461746564;note=NULL;payload=Blob:\x00\xFF;ratio=Double:3FB999999999999A;stamp=DateTime:2026-01-31T23:59:59.1234560:Unspecified;tags=ReadOnlyCollection`1:[String:61,String:62,];
    amount=Decimal:0.0000;big=Int64:0;day=DateOnly:12/31/9999;flag=NULL;id=Int32:3;label=String:;note=String:6B657074;payload=NULL;ratio=Double:4004000000000000;stamp=DateTime:2000-02-29T12:00:00.0000000:Unspecified;tags=NULL;
    amount=Decimal:1.5000;big=Int64:42;day=DateOnly:02/29/2024;flag=Boolean:False;id=Int32:4;label=String:6A6F75726E616C;note=String:617070656E646564;payload=Blob:*;ratio=Double:8000000000000000;stamp=DateTime:2024-02-29T06:07:08.9000000:Unspecified;tags=ReadOnlyCollection`1:[String:7A,];
    sequence=Int64:2

    """;

var token = CancellationToken.None;

if (args is not [var mode, var path, ..]
    || !((mode == "write" && args.Length == WriteArgumentCount && args[2] is "legacy" or "paged") || (mode == "read" && args.Length == ReadArgumentCount)))
{
    await Console.Error.WriteLineAsync("Usage: ReactiveDB.StorageExchange write <path> <legacy|paged> | read <path>").ConfigureAwait(false);
    return UsageError;
}

await Console.Out.WriteLineAsync($"runtime={RuntimeInformation.FrameworkDescription}").ConfigureAwait(false);

try
{
    var report = mode == "write"
        ? await WriteAsync(path, args[2] == "paged", token).ConfigureAwait(false)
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
static async Task<string> WriteAsync(string path, bool paged, CancellationToken token)
{
    if (File.Exists(path) || Directory.Exists($"{path}.wal"))
    {
        throw new IOException("The exchange destination must not exist.");
    }

    await using var database = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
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
    if (paged)
    {
        await database.CheckpointPagedAsync(token).ConfigureAwait(false);
    }
    else
    {
        await database.CheckpointAsync(token).ConfigureAwait(false);
    }

    var checkpointVersion = database.Current.Version;
    _ = await database.ExecuteSqlAsync(
        "INSERT INTO items VALUES (4, 'journal', 1.5, -0.0, FALSE, 42, DATE '2024-02-29', TIMESTAMP '2024-02-29 06:07:08.9', '\\x2A'::BLOB, ['z'], 'appended')",
        token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("UPDATE items SET label = 'alpha updated', amount = amount + 1 WHERE id = 1", token).ConfigureAwait(false);
    _ = await database.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", token).ConfigureAwait(false);
    _ = await database.ExecuteReturningAsync("SELECT nextval('ids') AS id", token).ConfigureAwait(false);
    var values = await RenderAsync(database.Current, token).ConfigureAwait(false);
    return Report(database.Current.Version, checkpointVersion, values);
}

// Verifies the offline integrity view and a full open without issuing writes.
static async Task<string> ReadAsync(string path, CancellationToken token)
{
    var checkedSnapshot = await DatabaseIntegrity.CheckAsync(path, new(), token).ConfigureAwait(false);
    var checkedValues = await RenderAsync(checkedSnapshot, token).ConfigureAwait(false);
    await using var database = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
    var values = await RenderAsync(database.Current, token).ConfigureAwait(false);
    if (checkedSnapshot.Version != database.Current.Version || !string.Equals(checkedValues, values, StringComparison.Ordinal))
    {
        throw new InvalidDataException("Integrity check and open recovered different commits.");
    }

    return Report(database.Current.Version, null, values);
}

// Produces type-qualified invariant text for every recovered value and the sequence position.
static async Task<string> RenderAsync(DatabaseSnapshot snapshot, CancellationToken token)
{
    var text = new StringBuilder();
    await foreach (var row in snapshot.QuerySql(Query, token).ConfigureAwait(false))
    {
        var names = new string[row.Count];
        var index = 0;
        foreach (var pair in row)
        {
            names[index] = pair.Key;
            index++;
        }

        Array.Sort(names, StringComparer.Ordinal);
        foreach (var name in names)
        {
            _ = text.Append(name).Append('=');
            Append(text, row[name]);
            _ = text.Append(';');
        }

        _ = text.Append('\n');
    }

    await foreach (var row in snapshot.QuerySql(SequenceQuery, token).ConfigureAwait(false))
    {
        _ = text.Append("sequence=");
        Append(text, row["last"]);
        _ = text.Append('\n');
    }

    return text.ToString();
}

static void Append(StringBuilder text, object? value)
{
    if (value is null)
    {
        _ = text.Append("NULL");
    }
    else if (value is string item)
    {
        _ = text.Append("String:").Append(Convert.ToHexString(Encoding.UTF8.GetBytes(item)));
    }
    else if (value is byte[] bytes)
    {
        _ = text.Append("Byte[]:").Append(Convert.ToHexString(bytes));
    }
    else if (value is double number)
    {
        _ = text.Append("Double:").Append(BitConverter.DoubleToInt64Bits(number).ToString("X16", CultureInfo.InvariantCulture));
    }
    else if (value is DateTime moment)
    {
        _ = text.Append("DateTime:").Append(moment.ToString("O", CultureInfo.InvariantCulture)).Append(':').Append(moment.Kind);
    }
    else if (value is IFormattable formattable)
    {
        _ = text.Append(value.GetType().Name).Append(':').Append(formattable.ToString(null, CultureInfo.InvariantCulture));
    }
    else if (value is IEnumerable items)
    {
        _ = text.Append(value.GetType().Name).Append(":[");
        foreach (var element in items)
        {
            Append(text, element);
            _ = text.Append(',');
        }

        _ = text.Append(']');
    }
    else
    {
        _ = text.Append(value.GetType().Name).Append(':').Append(value);
    }
}

static string Report(long version, long? checkpointVersion, string values)
{
    if (!string.Equals(values, Expected, StringComparison.Ordinal))
    {
        throw new InvalidDataException($"Recovered logical values differ from the expected exchange contents:\n{values}");
    }

    return $"version={version.ToString(CultureInfo.InvariantCulture)}\n"
        + (checkpointVersion is { } checkpoint ? $"checkpoint-version={checkpoint.ToString(CultureInfo.InvariantCulture)}\n" : string.Empty)
        + $"values-sha256={Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(values)))}";
}
