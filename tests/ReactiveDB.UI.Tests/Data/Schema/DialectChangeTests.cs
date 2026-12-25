// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the changes of tables on real databases.</summary>
public sealed class DialectChangeTests
{
    /// <summary>Fewest changes that every source must carry out.</summary>
    private const int Fewest = 45;

    /// <summary>Every change gives the requested definition and keeps the rows.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    public async Task ChangesGiveTheRequestedDefinition(DialectEngine engine)
    {
        var (count, failures) = await DialectRoundTrip.RunAllAsync(engine);
        await Assert.That(failures).IsEmpty();
        await Assert.That(count).IsGreaterThanOrEqualTo(DialectServer.IsAvailable(engine) ? Fewest : 0);
    }

    /// <summary>A renamed column is also renamed in the parts of the table that a form left as they were.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsFollowRenamedColumns(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = DialectTables.Find(source, DialectTables.Orders);
        var edited = DialectEdit.Start(table);
        var complete = DialectEdit.Rename(DialectEdit.Rename(edited, DialectTables.Label, "title"), DialectTables.Quantity, "amount");
        var partial = edited with { Columns = complete.Columns };
        await Assert.That(Write(source, table, partial)).IsEqualTo(Write(source, table, complete));
    });

    /// <summary>A failing step leaves the table as it was, and the recovery statements make the connection usable again.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedScriptsChangeNothing(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var tables = DialectTables.Create(source);
        foreach (var table in tables)
        {
            await source.RunAsync(source.Dialect.Create(table));
        }

        await source.Run(DialectTables.Rows(source));
        var item = source.Table(DialectTables.Orders);
        var stored = (await source.Read(item))!;
        var changed = DialectEdit.Drop(DialectEdit.Start(stored), DialectTables.Note);
        var steps = source.Dialect.Alter(stored, changed with { Checks = [new("ck_orders_high", "quantity > 1")] });
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => source.RunAsync(steps));
        foreach (var statement in source.Dialect.Recovery)
        {
            await source.TryAsync(statement);
        }

        var actual = (await source.Read(item))!;
        await Assert.That(DialectDescription.Describe(source, actual)).IsEqualTo(DialectDescription.Describe(source, stored));
        await source.RunAsync(source.Dialect.Alter(stored, changed));
        await Assert.That((await source.Read(item))!.Column(DialectTables.Note)).IsNull();
    });

    /// <summary>Writes the script of a change without quotes, which the forms may leave out.</summary>
    /// <param name="source">Source.</param>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>The script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Write(DialectSource source, TableModel before, TableModel after) =>
        source.Dialect.Script(source.Dialect.Alter(before, after)).Replace("`", string.Empty, StringComparison.Ordinal).Replace("\"", string.Empty, StringComparison.Ordinal)
            .Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
}
