// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the readers of stored SQL definitions.</summary>
public sealed class DefinitionTextTests
{
    /// <summary>Quotes, comments and nested parentheses do not end a definition too early.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTables()
    {
        var table = StoredTable.Parse("""
            CREATE TABLE [a (b] ( -- first, (comment
              id INTEGER CONSTRAINT pk PRIMARY KEY DESC, "x,y" TEXT DEFAULT ('a)') CHECK ("x,y" <> ')'),
              /* CHECK (0) */ both AS (id + length("x,y")) STORED, next INT GENERATED ALWAYS AS ((id) * 2),
              ref INT CONSTRAINT one REFERENCES t(id), CONSTRAINT two FOREIGN KEY (ref, id) REFERENCES u,
              CONSTRAINT three UNIQUE (ref, "x,y"), CONSTRAINT four CHECK (ref > 0 AND (id < 5)));
            """);
        await Assert.That(CatalogText.Describe(new TableModel(new(CatalogKind.Table, "t"), [], [], [], table.Checks, []))).IsEqualTo("""
            Table t
              check ("x,y" <> ')')
              check four(ref > 0 AND (id < 5))
            """);
        await Assert.That(table.Computed["both"]).IsEqualTo("id + length(\"x,y\")");
        await Assert.That(table.Computed["next"]).IsEqualTo("(id) * 2");
        await Assert.That(table.KeyName(true, ["id"])).IsEqualTo("pk");
        await Assert.That(table.KeyName(false, ["ref", "x,y"])).IsEqualTo("three");
        await Assert.That(table.KeyName(false, ["x,y", "ref"])).IsNull();
        await Assert.That(table.ReferenceName(["ref"])).IsEqualTo("one");
        await Assert.That(table.ReferenceName(["ref", "id"])).IsEqualTo("two");
        await Assert.That(table.HasNoRowNumber).IsTrue();
        await Assert.That(StoredTable.Parse(null).Checks).IsEmpty();
    }

    /// <summary>Index parts keep expressions, and the condition is separate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsIndexes()
    {
        var index = new IndexText("CREATE UNIQUE INDEX \"i (x\" ON t (coalesce(a, ','), b COLLATE NOCASE DESC) WHERE a IN (1, 2)");
        await Assert.That(index.Part(0)).IsEqualTo("coalesce(a, ',')");
        await Assert.That(index.Filter).IsEqualTo("a IN (1, 2)");
        await Assert.That(new IndexText("CREATE INDEX i ON t (a)").Filter).IsNull();
    }

    /// <summary>The order of index parts comes from the statement, also after columns got another name.</summary>
    /// <param name="definition">Stored statement.</param>
    /// <param name="parts">Parts of the model, separated by bars.</param>
    /// <param name="expected">Parts with their order, separated by bars.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE INDEX [a (b)] ON [t] ([new, ]] name] DESC, [id]) INCLUDE ([size]) WHERE [size]>(5)", "old|id", "old|id")]
    [Arguments("CREATE INDEX [a (b)] ON [t] ([old] DESC, [a, ]] b] DESC, [id]) INCLUDE ([size])", "new|id|a, ] b", "new DESC|id|a, ] b DESC")]
    [Arguments("CREATE INDEX i ON s.t USING btree (lower((old)::text) DESC NULLS LAST, id DESC)", "lower(new::text)|id ASC", "lower(new::text) DESC NULLS LAST|id ASC")]
    [Arguments("CREATE INDEX i ON `t` (`old`, `id`)", "new|id DESC", "new|id DESC")]
    [Arguments("CREATE CLUSTERED COLUMNSTORE INDEX i ON [t]", "id", "id")]
    public async Task ReadsOrder(string definition, string parts, string expected)
    {
        var index = new IndexModel("i", false, parts.Split('|'), Definition: definition);
        var renamed = new SqlRename(new Dictionary<string, string>(StringComparer.Ordinal) { ["old"] = "new" }, static name => name);
        await Assert.That(string.Join('|', IndexOrder.Read(index, renamed))).IsEqualTo(expected);
    }

    /// <summary>A part whose order is removed says so, because it would get the stored order again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesOrder()
    {
        var index = new IndexModel("i", false, ["a", "b"], Definition: "CREATE INDEX i ON t (a DESC, b)");
        await Assert.That(string.Join('|', IndexOrder.Change(index, ["b", "a", "c DESC"]))).IsEqualTo("b|a ASC|c DESC");
        await Assert.That(string.Join('|', IndexOrder.Change(index, ["a DESC"]))).IsEqualTo("a DESC");
        await Assert.That(string.Join('|', IndexOrder.Change(null, ["a"]))).IsEqualTo("a");
        await Assert.That(string.Join('|', IndexOrder.Read(index with { Parts = IndexOrder.Change(index, ["a"]) }))).IsEqualTo("a ASC");
    }

    /// <summary>Additional columns are copied up to the parenthesis that closes their list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsAdditionalColumns()
    {
        await Assert.That(IndexPart.Included("CREATE INDEX [INCLUDE] ON [t] ([a]) INCLUDE ([a ) b], [c]) WHERE [a]>(5)")).IsEqualTo(" INCLUDE ([a ) b], [c])");
        await Assert.That(IndexPart.Included("CREATE INDEX i ON t (include)")).IsEmpty();
        await Assert.That(IndexPart.Included(null)).IsEmpty();
    }

    /// <summary>Triggers state when they run.</summary>
    /// <param name="sql">Stored statement.</param>
    /// <param name="expected">Expected event.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TRIGGER a AFTER INSERT ON t BEGIN SELECT 1; END", "AFTER INSERT")]
    [Arguments("CREATE TEMP TRIGGER IF NOT EXISTS \"after\" INSTEAD OF UPDATE OF a, b ON t BEGIN DELETE FROM t; END", "INSTEAD OF UPDATE")]
    [Arguments("CREATE TRIGGER a DELETE ON t BEGIN SELECT 1; END", "BEFORE DELETE")]
    public async Task ReadsTriggers(string sql, string expected) => await Assert.That(TriggerText.Event(sql)).IsEqualTo(expected);

    /// <summary>Names are found as whole identifiers, never inside text or comments.</summary>
    /// <param name="sql">Expression.</param>
    /// <param name="expected">Whether it uses the column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("price > 0", true)]
    [Arguments("lower([Price])", true)]
    [Arguments("prices > 0", false)]
    [Arguments("a = 'price' -- price", false)]
    [Arguments(null, false)]
    public async Task FindsNames(string? sql, bool expected) => await Assert.That(SqlExpression.Mentions(sql, "price")).IsEqualTo(expected);

    /// <summary>A star reads every column, unlike a product or a count.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Whether it reads the column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM t", true)]
    [Arguments("SELECT a, t.* FROM t", true)]
    [Arguments("SELECT count(*), a * 2 FROM t", false)]
    public async Task FindsStars(string sql, bool expected) => await Assert.That(SqlExpression.ReadsColumn(sql, "price")).IsEqualTo(expected);

    /// <summary>Equal column names are ordered by table and schema, whatever order a server returns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdersEqualNames()
    {
        const string name = "id";
        CatalogItem[] columns = [Column("b", "x"), Column("a", "y"), Column("b", "a"), Column("a", "x")];
        var forward = CatalogSearch.Parse(name).Select([], [.. columns], columns.Length - 1);
        Array.Reverse(columns);
        var backward = CatalogSearch.Parse(name).Select([], [.. columns], columns.Length - 1);
        await Assert.That(CatalogText.Items(forward)).IsEqualTo("Column x.a.id\nColumn y.a.id\nColumn a.b.id");
        await Assert.That(CatalogText.Items(backward)).IsEqualTo(CatalogText.Items(forward));

        static CatalogItem Column(string table, string schema) => new(CatalogKind.Column, name, schema) { Owner = table };
    }

    /// <summary>Only parentheses that enclose the whole expression are removed.</summary>
    /// <param name="expression">Stored expression.</param>
    /// <param name="expected">Expected expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("((a > 0))", "a > 0")]
    [Arguments("(a) > (b)", "(a) > (b)")]
    [Arguments("(')' || a)", "')' || a")]
    [Arguments(null, null)]
    public async Task RemovesParentheses(string? expression, string? expected) => await Assert.That(SqlExpression.Unwrap(expression)).IsEqualTo(expected);
}
