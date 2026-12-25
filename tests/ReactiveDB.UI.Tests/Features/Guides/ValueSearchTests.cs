// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Finds values in tables of every source.</summary>
public sealed class ValueSearchTests
{
    /// <summary>The rows and the columns with a text or a number are found, and the query returns the same rows.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task FindsTextsAndNumbers(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, ChangeCases.Script);
        await Assert.That(await FindAsync(shop, "members", "oslo")).IsEqualTo("2: city 2");
        await Assert.That(await FindAsync(shop, "members", "30")).IsEqualTo("1: age 1");
        await Assert.That(await FindAsync(shop, "loose", "2")).IsEqualTo("1: amount 1");
        await Assert.That(await FindAsync(shop, "loose", "it's 100%")).IsEqualTo("0: ");
    }

    /// <summary>Searches a table.</summary>
    /// <param name="shop">Source.</param>
    /// <param name="name">Table.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>The number of rows and the columns.</returns>
    private static async Task<string> FindAsync(GuideShop shop, string name, string text)
    {
        var match = await ValueSearch.FindAsync(shop.Source, shop.Model(name), text, CancellationToken.None);
        var rows = await shop.RunAsync(match.Sql);
        await Assert.That(rows.Length == 0 ? 0 : rows.Split(';').Length).IsEqualTo((int)match.Rows);
        var columns = new List<string>();
        foreach (var (column, count) in match.Columns)
        {
            columns.Add($"{column} {count}");
        }

        return $"{match.Rows}: {string.Join(", ", columns)}";
    }
}
