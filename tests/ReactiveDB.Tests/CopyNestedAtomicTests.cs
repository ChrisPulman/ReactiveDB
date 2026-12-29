// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested JSON COPY failures preserve committed rows and destination files.</summary>
public sealed class CopyNestedAtomicTests
{
    /// <summary>Previously published destination content.</summary>
    private const string Existing = "previous destination bytes";

    /// <summary>Destination file name.</summary>
    private const string Destination = "output.json";

    /// <summary>Invalid nested data in a later file rolls back all preceding imported rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterNestedConversionFailureRollsBackPathList()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("first.json"), "[{\"id\":2,\"items\":[1,2]}]");
        await File.WriteAllTextAsync(root.Combine("later.json"), "{\"id\":3,\"items\":[3]}\n{\"id\":4,\"items\":[1,\"bad\"]}\n");
        await File.WriteAllTextAsync(root.Combine(Destination), Existing);
        _ = await root.ExecuteAsync("CREATE TABLE t(id INTEGER PRIMARY KEY,items INTEGER[])");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1,[7])");
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM ['first.json','later.json'] (FORMAT JSON)"))
            .Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        var row = await root.Database.Current.QuerySql("SELECT id,items[1] AS item FROM t", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
        const int retainedItem = 7;
        await Assert.That(row["item"]).IsEqualTo(retainedItem);
        await Assert.That(await File.ReadAllTextAsync(root.Combine(Destination))).IsEqualTo(Existing);
        string[] expected = [root.Combine("first.json"), root.Combine("later.json"), root.Combine(Destination)];
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo(expected);
    }

    /// <summary>Composite map keys replace an existing JSON destination with an array of entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeMapKeyExportWritesEntries()
    {
        using var root = new TransferRoot();
        var destination = root.Combine(Destination);
        await File.WriteAllTextAsync(destination, Existing);
        _ = await root.ExecuteAsync("COPY (SELECT MAP([[1,2]],[3]) AS item) TO 'output.json' (FORMAT JSON, OVERWRITE true)");
        await Assert.That((await File.ReadAllTextAsync(destination)).Trim()).IsEqualTo("""{"item":[{"key":[1,2],"value":3}]}""");
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([destination]);
    }

    /// <summary>A tagged key keeps its member name in the array of entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TaggedMapKeyExportWritesEntries()
    {
        using var root = new TransferRoot();
        var destination = root.Combine(Destination);
        var source = new SqlResult(["item"], MapRows(SqlMap.FromConverted([new SqlUnion.Value("number", 1)], [1])));
        _ = await SqlTransferFiles.WriteAsync(source, destination, SqlTransferOptions.For(SqlTransferFormat.Json), CancellationToken.None);
        await Assert.That((await File.ReadAllTextAsync(destination)).Trim()).IsEqualTo("""{"item":[{"key":{"number":1},"value":1}]}""");
    }

    /// <summary>Rejects keys that produce the same name in a JSON object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollidingMapKeysLeaveNoStagedFile()
    {
        using var root = new TransferRoot();
        var source = new SqlResult(["item"], MapRows(SqlMap.FromConverted([1, "1"], [1, 1])));
        await Assert.That(async () => await SqlTransferFiles.WriteAsync(
            source,
            root.Combine(Destination),
            SqlTransferOptions.For(SqlTransferFormat.Json),
            CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Supplies a single raw map-valued result row.</summary>
    /// <param name="map">Map with a JSON-incompatible key set.</param>
    /// <returns>Query result rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> MapRows(SqlMap map)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["item"] = map };
    }
}
