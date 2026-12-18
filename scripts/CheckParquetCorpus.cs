#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:project ../src/ReactiveDB/ReactiveDB.csproj

using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB;

const int InvalidInput = 2;

const int Incomplete = 3;

const int TimeoutSeconds = 30;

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
            var expected = ReactiveDB.Tools.CheckParquetCorpus.Fixture(name);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await foreach (var row in Parquet.ReadAsync(stream, token))
            {
                if (row.Count == 0)
                {
                    throw new InvalidDataException("Empty row.");
                }

                var names = ReactiveDB.Tools.CheckParquetCorpus.FixtureColumns(name);
                if (names is not null && !row.Keys.SequenceEqual(names, StringComparer.Ordinal))
                {
                    throw new InvalidDataException($"Known fixture columns differ at row {count}.");
                }

                var cells = new List<string>();
                foreach (var cell in row.Values)
                {
                    cells.Add(ReactiveDB.Tools.CheckParquetCorpus.Key(cell));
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

namespace ReactiveDB.Tools
{
    /// <summary>Compares typed Parquet cells with reference data.</summary>
    file static class CheckParquetCorpus
    {
        /// <summary>Represents a null cell in the reference data.</summary>
        private const string NullCell = "<null>";

        /// <summary>Normalize the explicitly checked fixture values without losing signed half zero.</summary>
        /// <param name="value">Cell to format.</param>
        /// <returns>Canonical text for comparison with the fixture.</returns>
        internal static string Key(object? value) => value switch
        {
            null => NullCell,
            byte[] bytes => Convert.ToHexString(bytes),
            bool boolean => boolean ? "true" : "false",
            IReadOnlyDictionary<string, object?> fields => PairKeys(fields, "{", '}'),
            IEnumerable<KeyValuePair<object, object?>> entries => PairKeys(entries, "map[", ']'),
            IEnumerable items when value is not string => ItemKeys(items),
            Half half => Half.IsNaN(half) ? "NaN" : BitConverter.HalfToUInt16Bits(half).ToString("X4", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };

        /// <summary>Known cells from the Apache Parquet testing corpus; other files check structure and counts.</summary>
        /// <param name="name">Reference file name.</param>
        /// <returns>Expected data or null for files without this check.</returns>
        internal static string[]? Fixture(string name) => name switch
        {
            "old_list_structure.parquet" => ["[[1,2],[3,4]]"],
            "null_list.parquet" => ["[]"],
            "list_columns.parquet" => ["[1,2,3]|[s:3:abc,s:3:efg,s:3:hij]", "[<null>,1]|<null>", "[4]|[s:3:efg,<null>,s:3:hij,s:3:xyz]"],
            "nested_lists.snappy.parquet" => [
                "[[[s:1:a,s:1:b],[s:1:c]],[<null>,[s:1:d]]]|1",
                "[[[s:1:a,s:1:b],[s:1:c,s:1:d]],[<null>,[s:1:e]]]|1",
                "[[[s:1:a,s:1:b],[s:1:c,s:1:d],[s:1:e]],[<null>,[s:1:f]]]|1"],
            "nested_maps.snappy.parquet" => [
                "map[s:1:a:map[1:true,2:false]]|1|1",
                "map[s:1:b:map[1:true]]|1|1",
                "map[s:1:c:<null>]|1|1",
                "map[s:1:d:map[]]|1|1",
                "map[s:1:e:map[1:true]]|1|1",
                "map[s:1:f:map[3:true,4:false,5:true]]|1|1"],
            "map_no_value.parquet" => [
                "map[1:<null>,2:<null>,3:<null>]|[1,2,3]|[1,2,3]",
                "map[4:<null>,5:<null>,6:<null>]|[4,5,6]|[4,5,6]",
                "map[7:<null>,8:<null>,9:<null>]|[7,8,9]|[7,8,9]"],
            "repeated_primitive_no_list.parquet" => [
                "[0,1,2,3]|[s:3:foo,s:4:zero,s:3:one,s:3:two]|{Int32_list_in_group:[0,1,2,3],String_list_in_group:[s:3:foo,s:4:zero,s:3:one,s:3:two]}",
                "[]|[s:5:three]|{Int32_list_in_group:[],String_list_in_group:[s:5:three]}",
                "[4]|[s:4:four]|{Int32_list_in_group:[4],String_list_in_group:[s:4:four]}",
                "[5,6,7,8]|[s:4:five,s:3:six,s:5:seven,s:5:eight]|{Int32_list_in_group:[5,6,7,8],String_list_in_group:[s:4:five,s:3:six,s:5:seven,s:5:eight]}"],
            "single_nan.parquet" => [NullCell],
            "float16_zeros_and_nans.parquet" => [NullCell, "0000", "NaN"],
            "float16_nonzeros_and_nans.parquet" => [NullCell, "3C00", "C000", "NaN", "0000", "BC00", "8000", "4000"],
            "json.parquet" => ["{\"a\":1}", "{\"a\":1,\"b\":null}", "[1,null,3]", NullCell],
            "bson.parquet" => ["0C0000001061000100000000", "0F000000106100010000000A620000", NullCell],
            _ => null,
        };

        /// <summary>Preserve top-level field names and their schema order for nested reference fixtures.</summary>
        /// <param name="name">Reference file name.</param>
        /// <returns>Expected data or null for files without this check.</returns>
        internal static string[]? FixtureColumns(string name) => name switch
        {
            "old_list_structure.parquet" => ["a"],
            "null_list.parquet" => ["emptylist"],
            "list_columns.parquet" => ["int64_list", "utf8_list"],
            "nested_lists.snappy.parquet" => ["a", "b"],
            "nested_maps.snappy.parquet" => ["a", "b", "c"],
            "map_no_value.parquet" => ["my_map", "my_map_no_v", "my_list"],
            "repeated_primitive_no_list.parquet" => ["Int32_list", "String_list", "group_of_lists"],
            _ => null,
        };

        /// <summary>Formats struct fields and map entries in source order.</summary>
        /// <typeparam name="TKey">Field name or typed map key.</typeparam>
        /// <param name="entries">Ordered key and value pairs.</param>
        /// <param name="prefix">Opening delimiter.</param>
        /// <param name="suffix">Closing delimiter.</param>
        /// <returns>Canonical text for comparison with the fixture.</returns>
        private static string PairKeys<TKey>(IEnumerable<KeyValuePair<TKey, object?>> entries, string prefix, char suffix)
        {
            var result = new StringBuilder(prefix);
            foreach (var entry in entries)
            {
                if (result.Length > prefix.Length)
                {
                    _ = result.Append(',');
                }

                var key = typeof(TKey) == typeof(string) ? (string)(object)entry.Key! : NestedKey(entry.Key);
                _ = result.Append(key).Append(':').Append(NestedKey(entry.Value));
            }

            return result.Append(suffix).ToString();
        }

        /// <summary>Formats list elements in source order.</summary>
        /// <param name="items">Ordered list elements.</param>
        /// <returns>Canonical text for comparison with the fixture.</returns>
        private static string ItemKeys(IEnumerable items)
        {
            var result = new StringBuilder("[");
            foreach (var item in items)
            {
                if (result.Length > 1)
                {
                    _ = result.Append(',');
                }

                _ = result.Append(NestedKey(item));
            }

            return result.Append(']').ToString();
        }

        /// <summary>Tag nested strings so numeric text and the null marker cannot impersonate typed leaves.</summary>
        /// <param name="value">Cell to format.</param>
        /// <returns>Canonical text for comparison with the fixture.</returns>
        private static string NestedKey(object? value) => value is string text ? $"s:{text.Length}:{text}" : Key(value);
    }
}
