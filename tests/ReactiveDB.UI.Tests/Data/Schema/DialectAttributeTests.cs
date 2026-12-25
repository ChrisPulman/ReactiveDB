// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks that changes keep what a definition does not list, such as comments and the options of a view.</summary>
public sealed class DialectAttributeTests
{
    /// <summary>Changed table.</summary>
    private const string Notes = "notes";

    /// <summary>MySQL columns keep their character set, collation, comment and update rule when they are written again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MySqlColumnsKeepTheirAttributes() => DialectServer.OpenAsync(DialectEngine.MySql, static async source =>
    {
        var item = source.Table(Notes);
        await source.Run($"""
            CREATE TABLE {source.Dialect.Relation(item)} (
                id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                title varchar(20) CHARACTER SET latin1 COLLATE latin1_bin NOT NULL DEFAULT 'a' COMMENT 'it''s (the) title',
                changed timestamp NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp() COMMENT 'when',
                body json,
                size int GENERATED ALWAYS AS (length(title)) STORED)
            """);
        var stored = (await source.Read(item))!;
        var after = DialectEdit.Retype(DialectEdit.Start(stored), "title", "varchar(60)");
        await source.RunAsync(source.Dialect.Alter(stored, DialectEdit.Rotate(DialectEdit.Require(after, "body", true), 1)));
        var definition = (await source.Read(item))!.Definition;
        await Assert.That(definition).Contains("`title` varchar(60) CHARACTER SET latin1 COLLATE latin1_bin NOT NULL DEFAULT 'a' COMMENT 'it''s (the) title'");
        await Assert.That(definition).Contains("`changed` timestamp NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp() COMMENT 'when'");
        await Assert.That(definition).Contains("NOT NULL CHECK (json_valid(`body`))");
        await Assert.That(definition).Contains("STORED");
        await Assert.That(definition).Contains("AUTO_INCREMENT");
    });

    /// <summary>MySQL views keep their owner and rights when their query changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MySqlViewsKeepTheirOptions() => DialectServer.OpenAsync(DialectEngine.MySql, static async source =>
    {
        var item = source.Table("one") with { Kind = CatalogKind.View };
        var name = source.Dialect.Relation(item);
        await source.Run($"CREATE SQL SECURITY INVOKER VIEW {name} AS SELECT 1 AS a");
        var before = new TableModel(item, [], [], [], [], []) { Definition = (string)(await source.Query($"SHOW CREATE VIEW {name}"))[0][1]! };
        await source.RunAsync(source.Dialect.Alter(before, before with { Definition = before.Definition.Replace("select 1", "select 2", StringComparison.Ordinal) }));
        await Assert.That((string)(await source.Query($"SHOW CREATE VIEW {name}"))[0][1]!).Contains("SQL SECURITY INVOKER VIEW");
        await Assert.That(await source.ValueAsync($"SELECT a FROM {name}")).IsEqualTo("2");
    });

    /// <summary>PostgreSQL keeps stored views stored, and removes them with their own statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MaterializedViewsStayMaterialized() => DialectServer.OpenAsync(DialectEngine.PostgreSql, static async source =>
    {
        var item = source.Table("totals") with { Kind = CatalogKind.View, Detail = "MATERIALIZED VIEW" };
        var before = new TableModel(item, [], [], [], [], []) { Definition = "SELECT 1 AS a" };
        await source.RunAsync(source.Dialect.Create(before));
        var after = before with { Item = item with { Name = "sums" }, Definition = "CREATE MATERIALIZED VIEW totals AS SELECT 2 AS a" };
        await source.RunAsync(source.Dialect.Alter(before, after));
        await source.Run($"REFRESH MATERIALIZED VIEW {source.Dialect.Relation(after.Item)}");
        await Assert.That(await source.ValueAsync($"SELECT a FROM {source.Dialect.Relation(after.Item)}")).IsEqualTo("2");
        await source.RunAsync([source.Dialect.Drop(after.Item)]);
        await Assert.That(await source.TryAsync($"REFRESH MATERIALIZED VIEW {source.Dialect.Relation(after.Item)}")).IsNotNull();
    });

    /// <summary>PostgreSQL indexes keep their extra columns, method and order when a part changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PostgreSqlIndexesKeepTheirColumns() => DialectServer.OpenAsync(DialectEngine.PostgreSql, static async source =>
    {
        var item = source.Table(Notes);
        await source.Run($"""
            CREATE TABLE {source.Dialect.Relation(item)} (id integer, title text, size integer);
            CREATE INDEX notes_title ON {source.Dialect.Relation(item)} (lower(title) DESC NULLS LAST) INCLUDE (size) WHERE size > 0;
            CREATE INDEX notes_size ON {source.Dialect.Relation(item)} USING hash (size)
            """);
        var stored = (await source.Read(item))!;
        var index = stored.Indexes.Count == 0 ? throw new InvalidOperationException("No index was read.") : stored.Indexes[^1];
        await Assert.That(source.Dialect.Alter(stored, DialectEdit.Start(stored))).IsEmpty();
        var edited = index with { Parts = ["lower(title) DESC NULLS LAST", "id"] };
        await source.RunAsync(source.Dialect.Alter(stored, DialectEdit.Start(stored) with { Indexes = [new("notes_size", false, ["size"], "hash"), edited] }));
        var definitions = SqlList.Map((await source.Read(item))!.Indexes, static read => read.Definition!);
        await Assert.That(definitions[1]).Contains("(lower(title) DESC NULLS LAST, id) INCLUDE (size) WHERE (size > 0)");
        await Assert.That(definitions[0]).Contains("USING hash (size)");
    });
}
