// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Checks tasks over tables whose columns have spaces, quotes and reserved words in their names, as spreadsheets and old databases do.</summary>
public sealed class UnusualNamesTests
{
    /// <summary>Table with unusual names.</summary>
    private const string Table = "words";

    /// <summary>Tables for ReactiveDB, whose tables cannot have names with spaces, but whose views can.</summary>
    private const string NativeScript = """
        CREATE TABLE words (id INTEGER PRIMARY KEY, select INTEGER, when TIMESTAMP, group VARCHAR(20), order VARCHAR(20), from JSON, parent INTEGER);
        INSERT INTO words VALUES (1, 5, '2024-01-05 08:30:00', 'a', 'x y', '{"a b":1}', NULL), (2, 6, '2024-01-06 08:30:00', 'a', 'z', '{"a b":2}', 1),
          (3, 8, '2024-03-06 08:30:00', 'b', 'z', NULL, 1);
        CREATE VIEW visits AS SELECT id AS "Visit Id", select AS "Total (EUR)", when AS "Visit day",
          group AS "Group", order AS "Customer name", from AS "Notes as JSON", parent AS "Parent Id" FROM words;
        """;

    /// <summary>Table for the other sources. The brackets become the quotes of the source.</summary>
    private const string OtherScript = """
        CREATE TABLE words ([id] INTEGER PRIMARY KEY, [Total (EUR)] INTEGER, [when] MOMENT, [group] VARCHAR(20), [Customer's name] VARCHAR(20), [Notes as JSON] DOCUMENT, [Parent Id] INTEGER);
        INSERT INTO words VALUES (1, 5, '2024-01-05 08:30:00', 'a', 'x y', '{"a b":1}', NULL), (2, 6, '2024-01-06 08:30:00', 'a', 'z', '{"a b":2}', 1),
          (3, 8, '2024-03-06 08:30:00', 'b', 'z', NULL, 1);
        """;

    /// <summary>Tasks that need places, vectors, a table without a key, or a value that only the user knows.</summary>
    private static readonly string[] Others = ["nearby-places", "points-in-area", "along-route", "similar-rows", "change-values", "add-key"];

    /// <summary>Every task that suits the table answers with its first suggestions.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task TasksWork(string adapter)
    {
        await using var shop = await OpenAsync(adapter);
        var problems = await FindProblemsAsync(shop, Table);
        if (shop.Source.Flavor is SqlFlavor.Native)
        {
            problems.AddRange(await FindProblemsAsync(shop, "visits"));
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }

    /// <summary>Files with the headers of a spreadsheet answer the tasks too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesWork()
    {
        const string file = "Visits 2024.csv";
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, file),
            """
            Visit Id,Total (EUR),Visit day,Group,Customer name,JSON notes,Parent Id
            1,5,2024-01-05 08:30:00,a,x y,"{""a b"":1}",
            2,6,2024-01-06 08:30:00,a,z,"{""a b"":2}",1
            3,8,2024-03-06 08:30:00,b,z,,1
            """);
        await using var shop = await GuideShop.OpenFolderAsync(directory.Path);
        await Assert.That(string.Join('\n', await FindProblemsAsync(shop, file))).IsEmpty();
    }

    /// <summary>The suggested columns are the ones that a user would choose: a number that is no reference, the superior row and the documents.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task SuggestionsAreUseful(string adapter)
    {
        await using var shop = await OpenAsync(adapter);
        var table = shop.Source.Flavor is SqlFlavor.Native ? "visits" : Table;
        await Assert.That(await GuideAnswers.AskAsync(shop, "hierarchy", $"table={table}")).IsEqualTo("1|1|1|1|NULL;1 > 2|2|2|2|1;1 > 3|2|3|3|1");
        await Assert.That(await GuideAnswers.AskAsync(shop, "flatten-json", $"table={table}")).IsEqualTo("1|1;2|2;3|NULL");
        var total = new List<string>();
        foreach (var row in (await GuideAnswers.AskAsync(shop, "running-total", $"table={table}")).Split(';'))
        {
            total.Add(row[(row.LastIndexOf('|') + 1)..]);
        }

        await Assert.That(string.Join(' ', total)).IsEqualTo("5 11 19");
    }

    /// <summary>Creates the table.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>The source.</returns>
    private static Task<GuideShop> OpenAsync(string adapter)
    {
        if (adapter is GuideSources.Native)
        {
            return GuideShop.OpenAsync(adapter, NativeScript);
        }

        var quote = adapter == Servers.MySql ? "`" : "\"";
        return GuideShop.OpenAsync(adapter, OtherScript.Replace("[", quote, StringComparison.Ordinal).Replace("]", quote, StringComparison.Ordinal));
    }

    /// <summary>Performs every task that suits a table.</summary>
    /// <param name="shop">Source.</param>
    /// <param name="table">Table, view or file.</param>
    /// <returns>Failures.</returns>
    private static async Task<List<string>> FindProblemsAsync(GuideShop shop, string table)
    {
        var problems = new List<string>();
        foreach (var task in GuideCatalog.For(shop.Source))
        {
            if (Others.Contains(task.Id) || (task.Changes && shop.Model(table).Item.Kind is not CatalogKind.Table))
            {
                continue;
            }

            try
            {
                _ = await GuideAnswers.AskAsync(shop, task.Id, $"table={table}");
            }
            catch (Exception error)
            {
                problems.Add($"{table}, {task.Id}: {error.Message}");
            }
        }

        return problems;
    }
}
