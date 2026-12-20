// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies persisted macro defaults, overloads and legacy definitions.</summary>
public sealed class SqlMacroOverloadStorageTests
{
    /// <summary>Defaults and named arguments survive both recovery paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OverloadsSurviveReplayAndCheckpoint() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        const string definition = "CREATE MACRO persisted(x, y := 2) AS x + y, (a, b, c) AS a * b * c";
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(definition, token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(database.Current, "SELECT persisted(5) AS v")).IsEqualTo("7");
            await Assert.That(await ReadAsync(database.Current, "SELECT persisted(y := 4, x := 5) AS v")).IsEqualTo("9");
            await Assert.That(await ReadAsync(database.Current, "SELECT persisted(c => 4, a => 2, b => 3) AS v")).IsEqualTo("24");
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT persisted(x => 6) AS v")).IsEqualTo("8");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT persisted(2, 3, 5) AS v")).IsEqualTo("30");
    });

    /// <summary>Replacement and removal persist while legacy definitions retain their canonical form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacementDropAndLegacyRoundTrip() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        const string legacy = "CREATE MACRO legacy(x) AS x + x";
        await Assert.That(SqlMacro.Parse(legacy).Definition).IsEqualTo(legacy);
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(legacy, token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO changing(x, y := 1) AS x + y, (a, b, c) AS a + b + c", token);
            _ = await database.ExecuteSqlAsync("CREATE OR REPLACE MACRO changing(x, y := 10) AS x * y", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(database.Current, "SELECT changing(x := 3) AS v")).IsEqualTo("30");
            _ = await Assert.That(async () => await ReadAsync(database.Current, "SELECT changing(1, 2, 3) AS v")).Throws<FormatException>();
            await Assert.That(await ReadAsync(database.Current, "SELECT legacy(4) AS v")).IsEqualTo("8");
            _ = await database.ExecuteSqlAsync("DROP MACRO changing", token);
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT legacy(5) AS v")).IsEqualTo("10");
        _ = await Assert.That(async () => await ReadAsync(reopened.Current, "SELECT changing(3) AS v")).Throws<Exception>();
    });
}
