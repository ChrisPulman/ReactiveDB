#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:project ../src/ReactiveDB/ReactiveDB.csproj

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;

const int InvalidInput = 2;

const int Incomplete = 3;

const int TimeoutSeconds = 30;

const string NullCell = "<null>";

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/CheckParquetCorpus.cs --framework net10.0 -- <local-corpus-directory>");
    return InvalidInput;
}

try
{
    var corpus = Path.GetFullPath(args[0]);
    if (!Directory.Exists(corpus))
    {
        throw new ArgumentException("A local corpus directory is required.");
    }

    var paths = Directory.GetFiles(corpus, "*.parquet");
    Array.Sort(paths, StringComparer.Ordinal);
    if (paths.Length == 0)
    {
        throw new ArgumentException("Corpus contains no top-level .parquet files.");
    }

    var failures = 0;
    var gaps = 0;
    await Console.Out.WriteLineAsync($"RUNTIME\t{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
    foreach (var path in paths)
    {
        var name = Path.GetFileName(path);
        var corruptChecksum = name is "datapage_v1-corrupt-checksum.parquet" or "rle-dict-uncompressed-corrupt-checksum.parquet";
        var stage = "file-metadata";
        long count = 0;
        try
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
            var token = budget.Token;
            await using var stream = File.OpenRead(path);
            var file = await Parquet.ReadFileMetadataAsync(stream, token);
            stage = "column-metadata";
            var columns = await Parquet.ReadColumnMetadataAsync(stream, token);
            if ((long)columns.Count != (long)file.ColumnCount * (long)file.RowGroupCount)
            {
                throw new InvalidDataException("File and column chunk counts differ.");
            }

            for (var index = 0; index < columns.Count; index++)
            {
                var column = columns[index];
                if (column.RowGroupIndex != index / file.ColumnCount || column.NumValues < 0 || column.Path.Count == 0)
                {
                    throw new InvalidDataException("Column metadata disagrees with file group structure.");
                }

                var first = columns[index % file.ColumnCount];
                if (first.Path.Count != column.Path.Count)
                {
                    throw new InvalidDataException("Column path depth differs between row groups.");
                }

                for (var part = 0; part < first.Path.Count; part++)
                {
                    if (!string.Equals(first.Path[part], column.Path[part], StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("Column path differs between row groups.");
                    }
                }
            }

            stage = "sql-file-metadata";
            var fileRows = await Collect(Parquet.QueryParquetAsync(stream, "SELECT num_rows FROM parquet_file_metadata('input')", token));
            if (fileRows.Count != 1 || !Equals(fileRows[0]["num_rows"], file.RowCount))
            {
                throw new InvalidDataException("Typed and SQL file metadata differ.");
            }

            stage = "sql-column-metadata";
            var columnRows = await Collect(Parquet.QueryParquetAsync(stream, "SELECT num_values FROM parquet_metadata('input')", token));
            if (columnRows.Count != columns.Count)
            {
                throw new InvalidDataException("Typed and SQL column metadata differ.");
            }

            for (var index = 0; index < columns.Count; index++)
            {
                if (!Equals(columnRows[index]["num_values"], columns[index].NumValues))
                {
                    throw new InvalidDataException("Typed and SQL column value counts differ.");
                }
            }

            stage = "rows";
            var expected = Fixture(name);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await foreach (var row in Parquet.ReadAsync(stream, token))
            {
                if (row.Count == 0)
                {
                    throw new InvalidDataException("Empty row.");
                }

                var cells = new List<string>();
                foreach (var cell in row.Values)
                {
                    cells.Add(Key(cell));
                }

                var value = string.Join("|", cells);
                if (expected is not null && (count >= expected.Length || value != expected[count]))
                {
                    throw new InvalidDataException($"Known cell fixture differs at row {count}.");
                }

                hash.AppendData(Encoding.UTF8.GetBytes($"{value}\n"));
                count++;
            }

            if (count != file.RowCount || (expected is not null && count != expected.Length) || corruptChecksum)
            {
                throw new InvalidDataException("Row count differs or malformed checksum was accepted.");
            }

            await Console.Out.WriteLineAsync($"{name}\tPASS\trows={count}\tcells={(expected is null ? "unverified" : "fixture")}\tsha256={Convert.ToHexString(hash.GetHashAndReset())}");
        }
        catch (Exception error)
        {
            if (corruptChecksum && stage == "rows" && error is FormatException && error.Message.Contains("checksum", StringComparison.OrdinalIgnoreCase))
            {
                await Console.Out.WriteLineAsync($"{name}\tEXPECTED-CHECKSUM-REJECTION\t{stage}");
            }
            else
            {
                var unsupported = !corruptChecksum && error is NotSupportedException;
                gaps += unsupported ? 1 : 0;
                failures += unsupported ? 0 : 1;
                var description = error.Message.Replace('\n', ' ').Replace('\r', ' ');
                await Console.Out.WriteLineAsync($"{name}\t{(unsupported ? "UNSUPPORTED" : "FAIL")}\t{stage}\trows={count}\t{error.GetType().Name}: {description}");
            }
        }
    }

    await Console.Out.WriteLineAsync($"TOTAL\tfiles={paths.Length}\tfailures={failures}\tunsupported={gaps}");
    if (failures != 0)
    {
        return 1;
    }

    return gaps != 0 ? Incomplete : 0;
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync(error.Message);
    return InvalidInput;
}

// Materialize metadata query results for an ordered comparison.
static async Task<List<IReadOnlyDictionary<string, object?>>> Collect(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
{
    var result = new List<IReadOnlyDictionary<string, object?>>();
    await foreach (var row in rows)
    {
        result.Add(row);
    }

    return result;
}

// Normalize the explicitly checked fixture values without losing signed half zero.
static string Key(object? value) => value switch
{
    null => NullCell,
    byte[] bytes => Convert.ToHexString(bytes),
    Half half => Half.IsNaN(half) ? "NaN" : BitConverter.HalfToUInt16Bits(half).ToString("X4", CultureInfo.InvariantCulture),
    _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
};

// Known cells from the Apache Parquet testing corpus; other files check structure and counts.
static string[]? Fixture(string name) => name switch
{
    "single_nan.parquet" => [NullCell],
    "float16_zeros_and_nans.parquet" => [NullCell, "0000", "NaN"],
    "float16_nonzeros_and_nans.parquet" => [NullCell, "3C00", "C000", "NaN", "0000", "BC00", "8000", "4000"],
    "json.parquet" => ["{\"a\":1}", "{\"a\":1,\"b\":null}", "[1,null,3]", NullCell],
    "bson.parquet" => ["0C0000001061000100000000", "0F000000106100010000000A620000", NullCell],
    _ => null,
};
