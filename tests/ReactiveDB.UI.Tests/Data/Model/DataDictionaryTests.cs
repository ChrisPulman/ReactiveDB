// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Tests.Features.Model;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Describes real databases.</summary>
public sealed class DataDictionaryTests
{
    /// <summary>Tables with a relation, a view and names that have a meaning in Markdown and HTML.</summary>
    private const string Tables = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR(40) NOT NULL, note VARCHAR(20) DEFAULT 'a|b<i>');
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), total DECIMAL(10,2) CHECK (total < 1000));
        INSERT INTO customers VALUES (1, 'Ana', NULL), (2, 'Ben', NULL);
        CREATE INDEX orders_customer ON orders (customer_id);
        CREATE VIEW big_orders AS SELECT * FROM orders WHERE total > 100;
        """;

    /// <summary>Comment with special characters.</summary>
    private const string Comment = "People who buy <things> | & more";

    /// <summary>Every source is described with its columns, keys, relations, rules and queries.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DescribesEverySource(string adapter) => ModelSources.RunAsync(adapter, Tables, static async (session, schema) =>
    {
        var contents = await ModelContents.ReadAsync(session.Catalog!, schema, null, CancellationToken.None);
        var comments = await ColumnComments.ReadAsync(session, CancellationToken.None);
        var markdown = DictionaryForm.Write("Shop", contents, comments);
        await Assert.That(markdown).StartsWith("# Shop\n\n2 tables and 1 view with 1 relation.");
        await Assert.That(markdown).Contains("| [customers](#table-2) | Table | ").And.Contains("| Column | Type | Required | Default | Key |\n");
        await Assert.That(markdown).Contains("[Refers to customers](#table-2)").And.Contains("| Used by | [orders](#table-3) | id from customer\\_id |").And.Contains("| Condition |");
        await Assert.That(markdown).Contains("### Query\n\n```sql\n").And.Contains("a\\|b<i>");
        var page = DictionaryForm.Write("Shop", contents, comments, null, CancellationToken.None);
        await Assert.That(page).StartsWith("<!DOCTYPE html>").And.Contains("<a href=\"#table-2\">customers</a>").And.Contains("<h2 id=\"table-2\">customers</h2>");
        await Assert.That(page).Contains("a|b&lt;i&gt;").And.DoesNotContain("<i>").And.DoesNotContain("http");
    });

    /// <summary>The description of a single table names its relations in both directions and the number of its rows.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DescribesASingleTable(string adapter) => ModelSources.ShowAsync(
        adapter,
        $"{Tables}CREATE TABLE order_lines (order_id INTEGER NOT NULL REFERENCES orders(id));",
        static async (view, schema) =>
        {
            using var folder = new TemporaryDirectory();
            var name = schema?.Name;
            foreach (var file in (string[])["orders.md", "orders.html", "customers.md"])
            {
                var item = new CatalogItem(CatalogKind.Table, Path.GetFileNameWithoutExtension(file), name);
                var shown = FormProbe.Open(view, ModelFeature.Dictionary, item);
                await FormProbe.SetAsync(view, nameof(File), folder.File(file));
                Interface.Click(view.Shell.Dialogs, "Write description");
                await shown;
                await Assert.That(File.Exists(folder.File(file))).IsTrue();
            }

            var orders = await File.ReadAllTextAsync(folder.File("orders.md"));
            await Assert.That(orders).Contains("1 table with 2 relations.").And.Contains("| Refers to | customers | customer\\_id to id |")
                .And.Contains("| Used by | order\\_lines | id from order\\_id |");
            await Assert.That(orders).Contains("| Refers to customers |").And.DoesNotContain("](#table-2)");
            var page = await File.ReadAllTextAsync(folder.File("orders.html"));
            await Assert.That(page).Contains(">customers</text>").And.Contains(">order_lines</text>");
            var customers = await File.ReadAllTextAsync(folder.File("customers.md"));
            await Assert.That(customers).Matches("Table with (about )?\\d+ rows");
        });

    /// <summary>Comments of tables and columns are included.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncludesComments()
    {
        foreach (var adapter in Servers.All())
        {
            var comment = adapter switch
            {
                Servers.PostgreSql => $"COMMENT ON TABLE customers IS '{Comment}'; COMMENT ON COLUMN customers.name IS 'Full name';",
                Servers.MySql => $"ALTER TABLE customers COMMENT = '{Comment}'; ALTER TABLE customers MODIFY name VARCHAR(40) NOT NULL COMMENT 'Full name';",
                Servers.SqlServer => $"""
                    EXEC sp_addextendedproperty N'MS_Description', N'{Comment}', N'SCHEMA', N'dbo', N'TABLE', N'customers';
                    EXEC sp_addextendedproperty N'MS_Description', N'Full name', N'SCHEMA', N'dbo', N'TABLE', N'customers', N'COLUMN', N'name';
                    """,
                _ => null,
            };
            if (comment is null)
            {
                continue;
            }

            await ModelSources.RunAsync(adapter, $"{Tables}{comment}", static async (session, schema) =>
            {
                var contents = await ModelContents.ReadAsync(session.Catalog!, schema, null, CancellationToken.None);
                var page = DictionaryForm.Write("Shop", contents, await ColumnComments.ReadAsync(session, CancellationToken.None), null, CancellationToken.None);
                await Assert.That(page).Contains("<p>People who buy &lt;things&gt; | &amp; more</p>").And.Contains("<td>Full name</td>");
                await Assert.That(DictionaryForm.Write("Shop", contents, await ColumnComments.ReadAsync(session, CancellationToken.None))).Contains("| Key | Comment |").And.Contains("| Full name |");
            });
        }
    }
}
