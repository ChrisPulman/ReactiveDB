// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks which dialect belongs to a session, and how scripts are joined.</summary>
public sealed class DialectSelectionTests
{
    /// <summary>Every provider has its own dialect.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProvidersHaveTheirDialect()
    {
        await Assert.That(SqlDialects.For(ProviderDialect.Sqlite)).IsSameReferenceAs(SqlDialects.Sqlite);
        await Assert.That(SqlDialects.For(ProviderDialect.PostgreSql)).IsSameReferenceAs(SqlDialects.PostgreSql);
        await Assert.That(SqlDialects.For(ProviderDialect.MySql)).IsSameReferenceAs(SqlDialects.MySql);
        await Assert.That(SqlDialects.For(ProviderDialect.SqlServer)).IsSameReferenceAs(SqlDialects.SqlServer);
    }

    /// <summary>Open sessions offer their dialect.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionsOfferTheirDialect()
    {
        await using var native = SourceFactory.CreateMemory(1);
        await Assert.That(native.Dialect).IsSameReferenceAs(SqlDialects.Native);
        using var directory = new TemporaryDirectory();
        await using var file = await SourceFactory.OpenSqliteAsync(directory.File("data.db"), true, CancellationToken.None);
        await Assert.That(file.Dialect).IsSameReferenceAs(SqlDialects.Sqlite);
    }

    /// <summary>One statement needs no transaction, several share one, and some stay outside of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StepsAreJoined()
    {
        var (first, second) = (new DesignStep("A", "First"), new DesignStep("B", "Second"));
        var outside = second with { OutsideTransaction = true };
        await Assert.That(SqlDialects.Native.Script([])).IsEmpty();
        await Assert.That(SqlDialects.Native.Script([first])).IsEqualTo("A;\n");
        await Assert.That(SqlDialects.Native.Script([first, second])).IsEqualTo("BEGIN TRANSACTION;\nA;\nB;\nCOMMIT;\n");
        await Assert.That(SqlDialects.PostgreSql.Script([first, second, outside])).IsEqualTo("BEGIN TRANSACTION;\nA;\nB;\nCOMMIT;\nB;\n");
        await Assert.That(SqlDialects.MySql.Script([first, second])).IsEqualTo("A;\nB;\n");
    }

    /// <summary>Steps say in plain words what they do and whether they lose values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StepsAreDescribed()
    {
        var table = new TableModel(
            new(CatalogKind.Table, "items", "main"),
            [new("id", "bigint", true), new("name", "varchar(50)"), new("size", "integer")],
            [new("pk_items", true, ["id"])],
            [],
            [],
            []);
        var after = DialectEdit.Drop(DialectEdit.Retype(DialectEdit.Start(table), "id", "smallint"), "size");
        foreach (var dialect in (ISqlDialect[])[SqlDialects.PostgreSql, SqlDialects.MySql, SqlDialects.SqlServer])
        {
            var steps = dialect.Alter(table, DialectEdit.Require(after, "name", true));
            var retyped = Find(steps, "Change the type of id from bigint to smallint");
            await Assert.That(retyped.RewritesRows).IsTrue();
            await Assert.That(Find(steps, "Require a value in name").LosesData).IsFalse();
            await Assert.That(Find(steps, "Delete column size").LosesData).IsTrue();
        }

        await Assert.That(SqlDialects.PostgreSql.Drop(table.Item).Summary).IsEqualTo("Delete table items and all of its rows");
        await Assert.That(SqlDialects.PostgreSql.Drop(table.Item).LosesData).IsTrue();
    }

    /// <summary>Finds a step by its description.</summary>
    /// <param name="steps">Steps.</param>
    /// <param name="summary">Description.</param>
    /// <returns>The step.</returns>
    /// <exception cref="InvalidOperationException">No step has the description.</exception>
    private static DesignStep Find(IReadOnlyList<DesignStep> steps, string summary) => ((List<DesignStep>)[.. steps]).Find(step => step.Summary.StartsWith(summary, StringComparison.Ordinal))
        ?? throw new InvalidOperationException(string.Join('\n', SqlList.Map(steps, static step => step.Summary)));
}
