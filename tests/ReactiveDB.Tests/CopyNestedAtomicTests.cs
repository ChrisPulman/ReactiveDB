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

    /// <summary>Complex map keys cannot replace an existing JSON destination or leak staged files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComplexMapKeyExportPreservesDestination()
    {
        using var root = new TransferRoot();
        var destination = root.Combine(Destination);
        await File.WriteAllTextAsync(destination, Existing);
        var version = root.Database.Current.Version;
        const string sql = "COPY (SELECT MAP([[1,2]],[3]) AS item) TO 'output.json' (FORMAT JSON, OVERWRITE true)";
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<NotSupportedException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await File.ReadAllTextAsync(destination)).IsEqualTo(Existing);
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([destination]);
    }

    /// <summary>Rejects ambiguous canonical names and tagged values used as JSON object keys.</summary>
    /// <param name="tagged">Whether to use a tagged union key instead of colliding scalar keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnsupportedMapKeysLeaveNoStagedFile(bool tagged)
    {
        using var root = new TransferRoot();
        var map = tagged
            ? SqlMap.FromConverted([new SqlUnion.Value("number", 1)], [1])
            : SqlMap.FromConverted([1, "1"], [1, 1]);
        var source = new SqlResult(["item"], MapRows(map));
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
