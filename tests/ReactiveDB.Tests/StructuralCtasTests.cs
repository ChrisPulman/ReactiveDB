// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inferred persisted structural columns.</summary>
public sealed class StructuralCtasTests
{
    /// <summary>Materializes recursive structures containing lists.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nested()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE nested AS SELECT struct_pack(a := [1,2], child := struct_pack(b := 3)) AS v", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT v.child.b AS b FROM nested", CancellationToken.None).SingleAsync();
        const int expected = 3;
        await Assert.That(row["b"]).IsEqualTo(expected);
    }

    /// <summary>Recovers inferred structures from a persisted file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Reopen()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "structures.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE nested AS SELECT struct_pack(a := [1,2], child := struct_pack(b := 3)) AS v", CancellationToken.None);
                await file.CheckpointAsync(CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var row = await reopened.Current.QuerySql("SELECT v.child.b AS b FROM nested", CancellationToken.None).SingleAsync();
            const int expected = 3;
            await Assert.That(row["b"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks structural declarations and incompatible field sets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Inference()
    {
        SqlInferredType type = default;
        type.Observe(new SqlStructValue(new() { ["a"] = 1 }), 0);
        await Assert.That(type.Declaration()).IsEqualTo("STRUCT(a INTEGER)");
        await Assert.That(() => type.Observe(new SqlStructValue(new() { ["a"] = 1, ["b"] = 1 }), 0)).Throws<FormatException>();
        await Assert.That(() => type.Observe(new SqlStructValue(new() { ["b"] = 1 }), 0)).Throws<FormatException>();
        SqlInferredType unsupported = default;
        unsupported.Observe(new(), 0);
        await Assert.That(() => unsupported.Declaration()).Throws<FormatException>();
    }
}
