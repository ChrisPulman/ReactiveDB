// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies durable recovery of macros belonging to separate schemas.</summary>
public sealed class SqlMacroSchemaRecoveryTests
{
    /// <summary>Schema-qualified overloads and default-path declarations survive both recovery formats.</summary>
    /// <param name="checkpoint">Whether to checkpoint the journal before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversSchemaMacros(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("schema-macros.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA archive", token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO reporting.calc(x) AS x + 1, (x, y) AS x + y", token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO archive.calc(x) AS x + 10", token);
            _ = await database.ExecuteSqlAsync("SET schema = 'reporting'", token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO defaulted(x := 3) AS x * 2", token);
            _ = await database.ExecuteSqlAsync("CREATE TEMP MACRO ephemeral(x) AS x", token);
            await VerifyAsync(database.Current);
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current);
        await Assert.That(restored.Current.Definitions.TemporaryMacros).IsEmpty();
        _ = await Assert.That(async () => await ReadAsync(restored.Current, "SELECT ephemeral(1)")).Throws<Exception>();
    }

    /// <summary>Checks qualified evaluation and catalog identities independent of the current schema.</summary>
    /// <param name="snapshot">Catalog snapshot to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await ReadAsync(snapshot, "SELECT reporting.calc(2)")).IsEqualTo("3");
        await Assert.That(await ReadAsync(snapshot, "SELECT reporting.calc(2, 3)")).IsEqualTo("5");
        await Assert.That(await ReadAsync(snapshot, "SELECT archive.calc(2)")).IsEqualTo("12");
        await Assert.That(await ReadAsync(snapshot, "SELECT reporting.defaulted()")).IsEqualTo("6");
        var reporting = snapshot.Definitions.Macros[SqlSchemaNames.Key("reporting", "calc")];
        var archive = snapshot.Definitions.Macros[SqlSchemaNames.Key("archive", "calc")];
        var defaulted = snapshot.Definitions.Macros[SqlSchemaNames.Key("reporting", "defaulted")];
        await Assert.That(reporting.Name).IsEqualTo("calc");
        await Assert.That(archive.Name).IsEqualTo("calc");
        await Assert.That(defaulted.Name).IsEqualTo("defaulted");
        await Assert.That(reporting.Definition).Contains("reporting.calc");
        await Assert.That(archive.Definition).Contains("archive.calc");
        await Assert.That(defaulted.Definition).Contains("reporting.defaulted");
    }
}
