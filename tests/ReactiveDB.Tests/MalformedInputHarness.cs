// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ReactiveDB.Tests;

/// <summary>Shared seeds, decoders and outcome classification for malformed-input tests.</summary>
internal static class MalformedInputHarness
{
    /// <summary>Statement that creates a table using every persisted SQL value family.</summary>
    internal const string CreateTable =
        "CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT, score DOUBLE, tags VARCHAR[], meta STRUCT(a INTEGER, b TEXT), "
        + "at TIMESTAMP, d DECIMAL(10,2), m MAP(VARCHAR, INTEGER), payload BLOB)";

    /// <summary>Statement inserting populated and all-null rows.</summary>
    private const string InsertRows =
        "INSERT INTO items VALUES (1, 'one', 1.5, ['a','b'], {'a': 1, 'b': 'x'}, TIMESTAMP '2024-01-02 03:04:05', 12.34, MAP {'k': 1}, "
        + "'\\x01\\x02'::BLOB), (2, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL)";

    /// <summary>Rows in each generated Parquet seed.</summary>
    private const int ParquetRowCount = 6;

    /// <summary>Divisor selecting null text values.</summary>
    private const int NullTextPeriod = 2;

    /// <summary>Divisor selecting true Boolean values.</summary>
    private const int TruePeriod = 3;

    /// <summary>Length of the legacy SHA-256 frame prefix.</summary>
    private const int DigestBytes = 32;

    /// <summary>Runs every input and returns a description of each undocumented failure.</summary>
    /// <param name="inputs">Finite deterministic inputs.</param>
    /// <param name="decode">Decoder under test.</param>
    /// <param name="allowed">Documented failure types.</param>
    /// <param name="token">Corpus timeout token.</param>
    /// <returns>Accepted count, rejected count and undocumented failures.</returns>
    internal static async Task<(int Accepted, int Rejected, List<string> Failures)> ClassifyAsync(
        IEnumerable<byte[]> inputs,
        Func<byte[], Task> decode,
        Type[] allowed,
        CancellationToken token)
    {
        var accepted = 0;
        var rejected = 0;
        var failures = new List<string>();
        var index = 0;
        foreach (var input in inputs)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await decode(input);
                accepted++;
            }
            catch (Exception exception) when (Array.Exists(allowed, type => type == exception.GetType()))
            {
                rejected++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add($"case {index}: {exception.GetType().FullName}: {exception.Message} [{Convert.ToHexString(input)}]");
            }

            index++;
        }

        return (accepted, rejected, failures);
    }

    /// <summary>Reads every row so lazy decoders observe the full input.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="rows">Rows to consume.</param>
    /// <returns>Row count.</returns>
    internal static async Task<int> DrainAsync<T>(IAsyncEnumerable<T> rows)
    {
        var count = 0;
        await foreach (var _ in rows)
        {
            count++;
        }

        return count;
    }

    /// <summary>Applies the legacy checkpoint and journal frame: SHA-256 digest followed by the JSON payload.</summary>
    /// <param name="payload">JSON payload.</param>
    /// <returns>Framed bytes.</returns>
    internal static byte[] Frame(byte[] payload) => [.. SHA256.HashData(payload), .. payload];

    /// <summary>Mutates a framed JSON payload and recomputes its digest so decoding passes the checksum.</summary>
    /// <param name="mutator">Mutation source.</param>
    /// <param name="framed">Valid framed bytes.</param>
    /// <returns>Checksum-valid malformed content.</returns>
    internal static byte[] MutateFramedJson(BoundedMutator mutator, byte[] framed)
    {
        const int byteMutations = 4;
        var payload = framed.AsSpan(DigestBytes).ToArray();
        if (mutator.Next(byteMutations) == 0)
        {
            return Frame(mutator.Mutate(payload));
        }

        var root = mutator.Mutate(JsonNode.Parse(payload));
        return Frame(Encoding.UTF8.GetBytes(root?.ToJsonString() ?? "null"));
    }

    /// <summary>Creates a database with legacy, paged and generation 3 checkpoints and three journal segments.</summary>
    /// <param name="directory">Owned temporary directory.</param>
    /// <returns>Seed images keyed by format.</returns>
    internal static async Task<DatabaseSeeds> CreateDatabaseSeedsAsync(string directory)
    {
        var path = Path.Combine(directory, "seed.dbrx");
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateTable, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(InsertRows, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE INDEX items_name ON items(name)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW names AS SELECT name FROM items", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE ids", CancellationToken.None);
        await database.CheckpointAsync(CancellationToken.None);
        var legacy = await File.ReadAllBytesAsync(path);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3, 'three', 3.0, ['c'], {'a': 3, 'b': 'z'}, NULL, 1.00, MAP {'q': 2}, NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("UPDATE items SET name = 'uno' WHERE id = 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", CancellationToken.None);
        var journal = new List<KeyValuePair<string, byte[]>>();
        var segments = Directory.GetFiles($"{path}.wal");
        Array.Sort(segments, StringComparer.Ordinal);
        foreach (var segment in segments)
        {
            journal.Add(new(Path.GetFileName(segment), await File.ReadAllBytesAsync(segment)));
        }

        await database.CheckpointPagedAsync(CancellationToken.None);
        var paged = await File.ReadAllBytesAsync(path);
        await database.CheckpointFormat3Async(CancellationToken.None);
        var format3 = await File.ReadAllBytesAsync(path);
        return new(legacy, journal, paged, format3);
    }

    /// <summary>Writes a small Parquet file with nullable integer, text, floating-point and Boolean columns.</summary>
    /// <param name="compression">Page codec.</param>
    /// <param name="dictionary">Whether repeated text uses dictionary encoding.</param>
    /// <returns>Parquet bytes.</returns>
    internal static async Task<byte[]> CreateParquetAsync(ParquetCompression compression, bool dictionary)
    {
        await using var stream = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["id"] = typeof(long), ["name"] = typeof(string), ["score"] = typeof(double), ["flag"] = typeof(bool) };
        _ = await Parquet.WriteAsync(ParquetRows(), schema, stream, compression, true, dictionary, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Lists matching files in ordinal order so corpus replay is deterministic.</summary>
    /// <param name="directory">Directory to search.</param>
    /// <param name="pattern">File pattern.</param>
    /// <returns>Sorted absolute paths.</returns>
    internal static string[] SortedFiles(string directory, string pattern)
    {
        var files = Directory.GetFiles(directory, pattern);
        Array.Sort(files, StringComparer.Ordinal);
        return files;
    }

    /// <summary>Locates a retained malformed-input corpus directory in the source tree.</summary>
    /// <param name="surface">Corpus subdirectory.</param>
    /// <returns>Absolute directory path.</returns>
    /// <exception cref="DirectoryNotFoundException">The corpus cannot be found.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Corpus(string surface) => Fixtures(Path.Combine("MalformedInput", surface));

    /// <summary>Locates a fixture directory in the source tree.</summary>
    /// <param name="relative">Path below the fixture root.</param>
    /// <returns>Absolute directory path.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory cannot be found.</exception>
    internal static string Fixtures(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "ReactiveDB.Tests", "Fixtures", relative);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(relative);
    }

    /// <summary>Generates deterministic rows including nulls and repeated text.</summary>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ParquetRows()
    {
        const double scale = 1.5;
        for (var index = 0; index < ParquetRowCount; index++)
        {
            await Task.Yield();
            var row = new Dictionary<string, object?> { ["id"] = (long)index, ["name"] = index % NullTextPeriod == 0 ? "alpha" : null, ["score"] = index * scale, ["flag"] = index % TruePeriod == 0 };
            yield return row;
        }
    }

    /// <summary>Valid persisted images used as mutation seeds.</summary>
    /// <param name="Legacy">Framed JSON checkpoint.</param>
    /// <param name="Journal">Framed JSON journal segment names and images in commit order.</param>
    /// <param name="Paged">RDBPAGE1 checkpoint.</param>
    /// <param name="Format3">RDBRX003 checkpoint.</param>
    internal sealed record DatabaseSeeds(byte[] Legacy, IReadOnlyList<KeyValuePair<string, byte[]>> Journal, byte[] Paged, byte[] Format3);
}
