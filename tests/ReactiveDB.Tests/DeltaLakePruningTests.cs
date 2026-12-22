// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises typed partition restoration and pruning against real Parquet data.</summary>
public sealed class DeltaLakePruningTests
{
    /// <summary>Nonpartition column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Selected day partition.</summary>
    private const string SelectedDay = "Tuesday";

    /// <summary>Selected site and total fixture row count.</summary>
    private const int SelectedSite = 2;

    /// <summary>First physical value.</summary>
    private const int FirstValue = 10;

    /// <summary>Second physical value.</summary>
    private const int SecondValue = 20;

    /// <summary>Metadata and file additions for two partitioned files.</summary>
    private const string Actions = """
        {"metaData":{"format":{"provider":"parquet"},"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"value\",\"type\":\"integer\",\"nullable\":true,\"metadata\":{}},{\"name\":\"site\",\"type\":\"integer\",\"nullable\":true,\"metadata\":{}},{\"name\":\"day\",\"type\":\"string\",\"nullable\":true,\"metadata\":{}}]}","partitionColumns":["site","day"],"configuration":{}}}
        {"add":{"path":"a.parquet","partitionValues":{"site":"1","day":"Monday"}}}
        {"add":{"path":"b.parquet","partitionValues":{"site":"2","day":"Tuesday"}}}
        """;

    /// <summary>Reads partition values omitted from each physical Parquet file.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RestoresBothPartitionColumns()
    {
        var snapshot = await DeltaLakeFixture.ReplayAsync(Actions);
        var files = await CreateFilesAsync();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }

        var rows = await snapshot.ReadAsync(Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SelectedSite);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(FirstValue);
        await Assert.That(rows[0]["site"]).IsEqualTo(1);
        await Assert.That(rows[0]["day"]).IsEqualTo("Monday");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo(SecondValue);
        await Assert.That(rows[1]["site"]).IsEqualTo(SelectedSite);
        await Assert.That(rows[1]["day"]).IsEqualTo(SelectedDay);
    }

    /// <summary>Evaluates typed partition predicates before opening physical files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OpensOnlySelectedPartitionFiles()
    {
        var snapshot = await DeltaLakeFixture.ReplayAsync(Actions);
        var files = await CreateFilesAsync();
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }

        var rows = await snapshot.ReadPartitionsAsync(
            Resolve,
            static partition => Equals(partition["site"], SelectedSite) && Equals(partition["day"], SelectedDay),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(opened.Count).IsEqualTo(1);
        await Assert.That(opened[0]).IsEqualTo("b.parquet");
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(SecondValue);
        await Assert.That(rows[0]["site"]).IsEqualTo(SelectedSite);
        await Assert.That(rows[0]["day"]).IsEqualTo(SelectedDay);
    }

    /// <summary>Creates real physical files containing only the nonpartition column.</summary>
    /// <returns>Physical file contents indexed by path.</returns>
    private static async Task<Dictionary<string, byte[]>> CreateFilesAsync()
    {
        var files = new Dictionary<string, byte[]>();
        foreach (var (path, value) in new[] { ("a.parquet", FirstValue), ("b.parquet", SecondValue) })
        {
            await using var stream = new MemoryStream();
            IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [ValueColumn] = value }];
            _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [ValueColumn] = typeof(int) }, stream, CancellationToken.None);
            files.Add(path, stream.ToArray());
        }

        return files;
    }
}
