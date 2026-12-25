// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Tests.Data.Model;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Checks what the dialog of a new relation suggests.</summary>
public sealed class RelationFormTests
{
    /// <summary>The dialog suggests the column that is named after the other table, and never starts with the key of the table itself while another column can hold the value.</summary>
    /// <param name="parent">Referenced table.</param>
    /// <param name="columns">Columns of the referring table.</param>
    /// <param name="expected">Suggested column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("branches", "id INTEGER PRIMARY KEY, size INTEGER, branch_id INTEGER", "branch_id")]
    [Arguments("categories", "id INTEGER PRIMARY KEY, size INTEGER, category_id INTEGER", "category_id")]
    [Arguments("customers", "id INTEGER PRIMARY KEY, size INTEGER, customerid INTEGER", "customerid")]
    [Arguments("customers", "id INTEGER PRIMARY KEY, title VARCHAR, buyer INTEGER", "buyer")]
    [Arguments("customers", "id INTEGER PRIMARY KEY, title VARCHAR", "id")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SuggestsTheReferringColumn(string parent, string columns, string expected) => ModelSources.RunAsync(
        ModelSources.Native,
        $"CREATE TABLE {parent} (id INTEGER PRIMARY KEY); CREATE TABLE child ({columns});",
        async (session, _) =>
        {
            var child = await session.DescribeAsync(new(CatalogKind.Table, "child", "main"), CancellationToken.None);
            var target = await session.DescribeAsync(new(CatalogKind.Table, parent, "main"), CancellationToken.None);
            var form = new RelationForm(session, child, target).Create(string.Empty, null);
            var suggested = new List<object?>();
            foreach (var field in form.Fields)
            {
                if (field.Label.StartsWith("Column that holds", StringComparison.Ordinal))
                {
                    suggested.Add(field.Default);
                }
            }

            await Assert.That(suggested[0] as string).IsEqualTo(expected);
        });
}
