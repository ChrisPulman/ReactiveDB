// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks geometry values written by a newer version or an unknown domain.</summary>
public sealed class GeometryStorageVersionTests
{
    /// <summary>Identifier of the built-in geometry codec.</summary>
    private const string Identity = "spatial.geometry";

    /// <summary>Keeps unknown geometry encodings through a checkpoint and fails only when a value is read.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="value">Stored expression.</param>
    /// <param name="unknown">Whether to change the identifier instead of the version.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("GEOMETRY", "CAST('POINT (1 2)' AS GEOMETRY)", true)]
    [Arguments("GEOMETRY", "CAST('POINT (1 2)' AS GEOMETRY)", false)]
    [Arguments("GEOMETRY[]", "[CAST('POINT (1 2)' AS GEOMETRY)]", false)]
    [Arguments("VARIANT", "CAST('POINT (1 2)' AS GEOMETRY)", true)]
    [Arguments("VARIANT", "STRUCT_PACK(a := [CAST('POINT (1 2)' AS GEOMETRY), NULL], b := 1)", false)]
    public async Task UnknownGeometryIsKept(string type, string value, bool unknown)
    {
        using var file = new CodecDatabase();
        await file.RunAsync(null, $"CREATE TABLE t (id INTEGER, g {type})", $"INSERT INTO t VALUES (1, {value})");
        await file.CheckpointAsync();
        await file.RewriteAsync(json => unknown
            ? json.Replace(Identity, "future.geometry", StringComparison.Ordinal)
            : json.Replace("\"version\":1,", "\"version\":2,", StringComparison.Ordinal));
        var before = await file.EnvelopesAsync();
        await Assert.That(before.Length).IsEqualTo(1);
        await using (var database = await file.OpenAsync())
        {
            var error = await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT g FROM t")).Throws<ExtensionCodecUnavailableException>();
            await Assert.That(error!.CodecName).IsEqualTo(unknown ? "future.geometry" : Identity);
            await Assert.That(error.RegisteredVersion).IsEqualTo(unknown ? null : 1);
            _ = await database.ExecuteSqlAsync("UPDATE t SET id = 2", CancellationToken.None);
            await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT id FROM t")).IsEqualTo("2");
            await database.CheckpointAsync(CancellationToken.None);
        }

        await Assert.That(await file.EnvelopesAsync()).IsEquivalentTo(before);
    }

    /// <summary>Opens a unique generated column whose geometry inputs cannot be read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UniqueGeneratedValuesDoNotCollide()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(
            null,
            "CREATE TABLE t (g GEOMETRY, x VARCHAR GENERATED ALWAYS AS (CAST(g AS VARCHAR)) UNIQUE)",
            "INSERT INTO t VALUES ('POINT (1 2)'), ('POINT (3 4)')");
        await file.CheckpointAsync();
        await file.RewriteAsync(static json => json.Replace("\"version\":1,", "\"version\":2,", StringComparison.Ordinal));
        await using var database = await file.OpenAsync();
        await Assert.That(await ExtensionCodecStorageTests.TextAsync(database, "SELECT count(*) AS c FROM t")).IsEqualTo("2");
        await Assert.That(async () => await ExtensionCodecStorageTests.TextAsync(database, "SELECT x FROM t")).Throws<ExtensionCodecUnavailableException>();
    }

    /// <summary>Rejects an application envelope inside a variant geometry node.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ApplicationValueInVariantIsRejected()
    {
        using var file = new CodecDatabase();
        await file.RunAsync(null, "CREATE TABLE t (g VARIANT)", "INSERT INTO t VALUES (CAST('POINT (1 2)' AS GEOMETRY))");
        await file.CheckpointAsync();
        await file.RewriteAsync(static json => json.Replace(Identity, "app_money", StringComparison.Ordinal));
        await Assert.That(async () => await file.CheckpointAsync()).Throws<InvalidDataException>();
    }
}
