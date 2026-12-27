// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Compares finite-budget execution with the unlimited row engine and checks resource ownership.</summary>
internal static class SqlSpillFixture
{
    /// <summary>Runs a query without a budget and under an observed account.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="budget">Finite memory budget.</param>
    /// <param name="spills">Whether the budget must force temporary storage.</param>
    /// <returns>Assertion completion.</returns>
    internal static async Task AssertEquivalentAsync(Database database, string sql, long budget, bool spills)
    {
        var expected = Render(await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {budget.ToString(CultureInfo.InvariantCulture)}", CancellationToken.None);
        try
        {
            using var account = new SqlQueryResources(budget, long.MaxValue);
            using var scope = new SqlStatementLimits.AccountScope(account);
            var actual = Render(await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
            await Assert.That((sql, actual)).IsEqualTo((sql, expected));
            await Assert.That((sql, account.SpillBytesWritten > 0)).IsEqualTo((sql, spills));
            await Assert.That(account.PeakMemoryReservedBytes).IsLessThanOrEqualTo(budget);
            await ReleasedAsync(account);
        }
        finally
        {
            _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", CancellationToken.None);
        }
    }

    /// <summary>Runs a query that must fail under an observed account and checks its cleanup.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="limits">Memory and temporary disk budgets.</param>
    /// <param name="message">Required part of the error.</param>
    /// <returns>Assertion completion.</returns>
    internal static async Task AssertFailsAsync(Database database, string sql, (long Memory, long Disk) limits, string message)
    {
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {limits.Memory.ToString(CultureInfo.InvariantCulture)}", CancellationToken.None);
        using var account = new SqlQueryResources(limits.Memory, limits.Disk);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(message);
        await ReleasedAsync(account);
    }

    /// <summary>Checks that every reservation and file was returned.</summary>
    /// <param name="account">Statement account.</param>
    /// <returns>Assertion completion.</returns>
    internal static async Task ReleasedAsync(SqlQueryResources account)
    {
        await Assert.That(account.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(account.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(account.CleanupFailures).IsEmpty();
    }

    /// <summary>Reads one plan field under a budget.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="budget">Finite memory budget.</param>
    /// <param name="field">Plan field.</param>
    /// <returns>First value of the field.</returns>
    internal static async Task<object?> PlanAsync(Database database, string sql, long budget, string field)
    {
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {budget.ToString(CultureInfo.InvariantCulture)}", CancellationToken.None);
        try
        {
            return await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", field);
        }
        finally
        {
            _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", CancellationToken.None);
        }
    }

    /// <summary>Renders ordered rows with the CLR type of every value.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Comparable text.</returns>
    internal static string Render(Row[] rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            foreach (var (name, value) in row)
            {
                _ = text.Append(name).Append('=');
                Append(text, value);
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Renders a value and the items of a list.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="value">Value.</param>
    private static void Append(StringBuilder text, object? value)
    {
        _ = text.Append(value?.GetType().Name).Append(':');
        if (value is IReadOnlyList<object?> items)
        {
            foreach (var item in items)
            {
                Append(text, item);
            }

            return;
        }

        _ = value is double number
            ? text.Append(BitConverter.DoubleToInt64Bits(number)).Append(';')
            : text.Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append(';');
    }
}
