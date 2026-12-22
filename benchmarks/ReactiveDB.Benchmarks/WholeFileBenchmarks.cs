// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares granted whole-file reads with freshly opened caller-owned streams.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Whole file reader = {Reader}")]
public class WholeFileBenchmarks
{
    /// <summary>ASCII payload size shared by both execution paths.</summary>
    private const int PayloadSize = 65_536;

    /// <summary>Portable fixture file name.</summary>
    private const string FileName = "input";

    /// <summary>Immutable byte limit shared by granted reads.</summary>
    private static readonly FileQueryOptions Options = new(PayloadSize);

    /// <summary>Fixture directory granting access to one file.</summary>
    private string _root = null!;

    /// <summary>Full fixture file path.</summary>
    private string _path = null!;

    /// <summary>Identical SQL projection used by both execution paths.</summary>
    private string _query = null!;

    /// <summary>Database owning the file grant.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the whole-file table function.</summary>
    [Params("read_text", "read_blob")]
    public string Reader { get; set; } = "read_text";

    /// <summary>Creates the ASCII fixture and verifies both fully materialized results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A reader returns an unexpected payload.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reactivedb-whole-file-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, FileName);
        var expected = new string('a', PayloadSize);
        await File.WriteAllTextAsync(_path, expected);
        _database = new() { FileTransferRoot = _root };
        _query = $"SELECT content, size FROM {Reader}('{FileName}')";
        foreach (var rows in new[] { await Granted(), await CallerStream() })
        {
            if (rows.Length != 1 || !Equals(rows[0]["size"], (long)PayloadSize))
            {
                throw new InvalidOperationException("Unexpected whole-file result size.");
            }

            var content = rows[0]["content"];
            if (Reader == "read_text"
                ? !Equals(content, expected)
                : content is not Blob blob || !blob.Bytes.SequenceEqual(System.Text.Encoding.ASCII.GetBytes(expected)))
            {
                throw new InvalidOperationException("Unexpected whole-file payload.");
            }
        }
    }

    /// <summary>Deletes the isolated fixture after measurement.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    /// <summary>Reads the granted file through a fresh internally owned file stream.</summary>
    /// <returns>Materialized payload and size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Granted() =>
        _database.QueryFilesSqlAsync(_query, Options, CancellationToken.None).ToArrayAsync();

    /// <summary>Reads the same file through a fresh caller-owned file stream.</summary>
    /// <returns>Materialized payload and size.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> CallerStream()
    {
        await using var stream = File.OpenRead(_path);
        return await stream.QueryBlobReadAsync(_query, FileName, null, PayloadSize, CancellationToken.None).ToArrayAsync();
    }
}
