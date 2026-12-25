// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks a table with every type of SQL Server: its values are shown, found, sorted, changed and copied.</summary>
public sealed class SqlServerValuesTests
{
    /// <summary>Table with one column for each type.</summary>
    private const string Facts = "facts";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Row with values.</summary>
    private const string First = "1";

    /// <summary>Every row in the order of the key.</summary>
    private const string Both = "1 2";

    /// <summary>Every value looks as expected, finds its own row and can be sorted, searched and tested for its presence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ValuesAreShownAndFound() => RunAsync(static async page =>
    {
        var problems = new List<string>();
        for (var index = 0; index < SqlServerValues.All.Length; index++)
        {
            var (type, _, text) = SqlServerValues.All[index];
            var column = SqlServerValues.Name(index);
            Compare("text", page.Text(0, column), text);
            page.Select(0, column);
            page.Section.FilterByValue(FilterOperator.Equal);
            await ShowAsync("equal", First);
            page.Select(0, column);
            page.Section.FilterByValue(FilterOperator.NotEqual);
            await ShowAsync("different", "2");
            page.Section.Sort(index + 1, false, false);
            await ShowAsync("sort", null);
            page.Section.Sort(index + 1, true, false);
            await ShowAsync("sort down", null);
            foreach (var comparison in FilterText.Operators(page.Rows.Format(index + 1), false))
            {
                var words = text.Trim();
                var parsed = FilterParser.Parse(page.Rows.Table.Columns[index + 1], page.Rows.Format(index + 1), comparison, [words, words]);
                Compare($"{comparison} is read", parsed.Error, null);
                if (parsed.Condition is not { } condition)
                {
                    continue;
                }

                page.Section.ShowOnly([condition]);
                await ShowAsync($"{comparison}", comparison switch
                {
                    FilterOperator.NotEqual or FilterOperator.IsEmpty => "2",
                    FilterOperator.Less or FilterOperator.Greater => string.Empty,
                    _ => First,
                });
            }

            void Compare(string check, string? actual, string? expected)
            {
                if (actual != expected)
                {
                    problems.Add($"{type} {check}: {actual ?? "nothing"} instead of {expected ?? "nothing"}");
                }
            }

            async Task ShowAsync(string check, string? expected)
            {
                await page.SettleAsync();
                Compare($"{check} has an error", page.Rows.Pages.Status.Value.Error?.Message, null);
                var rows = page.Texts(Id);
                Compare(check, expected is null && rows is "2 1" ? Both : rows, expected ?? Both);
                page.Section.ShowAll();
                await page.SettleAsync();
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    });

    /// <summary>The search box finds the row by the text of every value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ValuesAreSearched() => RunAsync(static async page =>
    {
        var problems = new List<string>();
        foreach (var (type, _, text) in SqlServerValues.All)
        {
            // Bytes have no text to search.
            if (text.StartsWith("0x", StringComparison.Ordinal))
            {
                continue;
            }

            page.Layout.Find.Text = text.Trim();
            page.Section.FocusFind();
            page.Press(PhysicalKey.Enter);
            await page.SettleAsync();
            if (page.Rows.Pages.Status.Value.Error is not null || page.Texts(Id) != First)
            {
                problems.Add($"{type} search for {text}: {page.Rows.Pages.Status.Value.Error?.Message ?? page.Texts(Id)}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    });

    /// <summary>A copied row keeps every value, typed text is stored as it was shown, and rows with every type can be changed and removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ValuesAreChanged() => RunAsync(static async page =>
    {
        const int copy = 2;
        var edits = page.Rows.Edits!;
        await Assert.That(edits.Type(edits.Duplicate(0), 0, "3")).IsNull();
        var problems = new List<string>();
        for (var index = 0; index < SqlServerValues.All.Length; index++)
        {
            // The second row has no values. Types that nobody can type say so.
            var error = edits.Type(1, index + 1, edits.Text(0, index + 1));
            if (error is null == page.Rows.Format(index + 1).Kind is ValueKind.Fixed)
            {
                problems.Add($"{SqlServerValues.All[index].Type} typed: {error ?? "accepted"}");
            }
        }

        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsFalse().Because($"{page.Message} {page.Edits.Error}");
        for (var index = 0; index < SqlServerValues.All.Length; index++)
        {
            var isFixed = page.Rows.Format(index + 1).Kind is ValueKind.Fixed;
            Compare(copy, SqlServerValues.All[index].Text);
            Compare(1, isFixed ? string.Empty : SqlServerValues.All[index].Text);

            void Compare(int row, string expected)
            {
                if (page.Text(row, SqlServerValues.Name(index)) != expected)
                {
                    problems.Add($"{SqlServerValues.All[index].Type} in row {row + 1}: {page.Text(row, SqlServerValues.Name(index))}");
                }
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
        for (var index = 0; index < SqlServerValues.All.Length; index++)
        {
            await Assert.That(edits.Set(copy, index + 1, null)).IsNull().Because(SqlServerValues.All[index].Type);
        }

        await Assert.That(await edits.DeleteAsync(0, 1, CancellationToken.None)).IsEqualTo(1);
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
        await Assert.That(page.Texts(Id)).IsEqualTo("2 3");
        var flags = Array.ConvertAll([.. SqlServerValues.All.Index()], static value => $"CASE WHEN {SqlServerValues.Name(value.Index)} IS NULL THEN 0 ELSE 1 END");
        await Assert.That(await page.ReadAsync($"SELECT CONCAT({string.Join(", ", flags)}) FROM facts WHERE id = 3")).IsEqualTo(new('0', flags.Length));
    });

    /// <summary>The number that the server gives to a changed row is shown but never written, and a calculated column stays calculated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ServerValuesAreNotWritten()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const int amount = 1;
        const int doubled = 2;
        const int version = 3;
        var session = await scope.AnotherAsync();
        const string script = "CREATE TABLE facts (id int IDENTITY PRIMARY KEY, amount int, doubled AS amount * 2 PERSISTED, version rowversion); INSERT INTO facts (amount) VALUES (4)";
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Facts, scope.Schema));
            var edits = page.Rows.Edits!;
            var before = page.Text(0, nameof(version));
            await Assert.That(before).StartsWith("0x");
            await Assert.That(edits.Refusal(doubled)).IsNotNull();
            await Assert.That(edits.Refusal(version)).IsNotNull();
            await Assert.That(edits.Type(0, amount, "5")).IsNull();
            _ = edits.Duplicate(0);
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
            await Assert.That(page.Texts(nameof(amount))).IsEqualTo("5 5");
            await Assert.That(page.Texts(nameof(doubled))).IsEqualTo("10 10");
            await Assert.That(page.Text(0, nameof(version))).IsNotEqualTo(before);
            page.Select(1, nameof(version));
            page.Section.FilterByValue(FilterOperator.Equal);
            await page.SettleAsync();
            await Assert.That(page.Texts(Id)).IsEqualTo("2");

            // The search leaves out the number of the change, which has no text.
            page.Section.ShowAll();
            page.Layout.Find.Text = "10";
            page.Section.FocusFind();
            page.Press(PhysicalKey.Enter);
            await page.SettleAsync();
            await Assert.That(page.Rows.Pages.Status.Value.Error?.Message).IsNull();
            await Assert.That(page.Texts(Id)).IsEqualTo(Both);
        });
    }

    /// <summary>Opens the table of all types with a row of values and an empty row.</summary>
    /// <param name="check">Uses the rows.</param>
    /// <returns>Completion.</returns>
    private static async Task RunAsync(Func<TablePage, Task> check)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync(SqlServerValues.Create(Facts), CancellationToken.None);
        await Interface.RunAsync(async view => await check(await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Facts, scope.Schema))));
    }
}
