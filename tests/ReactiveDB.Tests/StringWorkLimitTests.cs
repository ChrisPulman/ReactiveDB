// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the limits and the cancellation of pattern matching and formatting (STRINGS-18).</summary>
public sealed class StringWorkLimitTests
{
    /// <summary>Diagnostic of a pattern that needs too much work.</summary>
    private const string ComplexPattern = "Invalid or excessively complex column-name pattern.";

    /// <summary>Diagnostic of a template with an unsupported width or precision.</summary>
    private const string InvalidSpecification = "Invalid format specification.";

    /// <summary>Diagnostic of a percent conversion with an unsupported width or precision.</summary>
    private const string PrintfLimit = "PRINTF width or precision exceeds its limit.";

    /// <summary>Requests above a limit fail with their exact diagnostic.</summary>
    /// <param name="expression">Oversized or adversarial call.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("regexp_matches(repeat('a', 1000), '(a*)*b')", ComplexPattern)]
    [Arguments("regexp_full_match(repeat('a', 1000), '(a*)*b')", ComplexPattern)]
    [Arguments("regexp_extract(repeat('a', 1000), '((a+)+)+b')", ComplexPattern)]
    [Arguments("regexp_extract_all(repeat('ab', 2048), 'a(b|a)*c')", ComplexPattern)]
    [Arguments("regexp_replace(repeat('a', 1000), '(a|aa)+b', 'x', 'g')", ComplexPattern)]
    [Arguments("string_split_regex(repeat('a', 1000), '(a*)*b')", ComplexPattern)]
    [Arguments("repeat('a', 1000) SIMILAR TO '(a*)*b'", ComplexPattern)]
    [Arguments("regexp_matches(repeat('a', 4097), 'a')", ComplexPattern)]
    [Arguments("regexp_matches('a', repeat('a', 513))", ComplexPattern)]
    [Arguments("format('{:1000001}', 1)", InvalidSpecification)]
    [Arguments("format('{:99999999999}', 1)", InvalidSpecification)]
    [Arguments("format('{:.100f}', 1)", InvalidSpecification)]
    [Arguments("format('{:.99999999999f}', 1)", InvalidSpecification)]
    [Arguments("format('{:{}}', 1, 1000001)", InvalidSpecification)]
    [Arguments("printf('%1000001d', 1)", PrintfLimit)]
    [Arguments("printf('%.100f', 1)", PrintfLimit)]
    [Arguments("printf('%99999999d', 1)", "Invalid PRINTF conversion.")]
    public async Task RejectsWorkAboveLimit(string expression, string message)
    {
        var error = await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS v", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Requests exactly at a limit still return the complete result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsWorkAtLimit()
    {
        const long matches = 4096;
        const long width = 1_000_000;
        const long digits = 101;
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_matches(repeat('a', 4096), 'a'), regexp_full_match(repeat('a', 512), repeat('a', 512)), "
            + "len(regexp_extract_all(repeat('a', 4096), 'a')), length(format('{:1000000}', 1)), length(printf('%1000000d', 1)), "
            + "length(format('{:.99f}', 1.5)), length(printf('%.99f', 1.5))",
            [[true, true, matches, width, width, digits, digits]]);
    }

    /// <summary>A query cancelled while its operands are read does not finish the remaining scalar work.</summary>
    /// <param name="expression">Work over the column that requests cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("regexp_matches(v, 'a+b')")]
    [Arguments("regexp_full_match(v, '(a|b)*')")]
    [Arguments("regexp_extract(v, 'a+b')")]
    [Arguments("regexp_extract_all(v, 'a')")]
    [Arguments("regexp_replace(v, 'a', 'x', 'g')")]
    [Arguments("string_split_regex(v, 'a')")]
    [Arguments("v SIMILAR TO '(a|b)*'")]
    [Arguments("format('{} {}', v, v)")]
    [Arguments("printf('%s %s', v, v)")]
    public async Task CancelledOperandStopsWork(string expression)
    {
        using var cancellation = new CancellationTokenSource();
        var database = await CreateAsync(cancellation.Cancel);
        await using var rows = database.Current.QuerySql($"SELECT {expression} AS result FROM inputs", cancellation.Token).GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation from another thread stops one search that needs millions of evaluations for a single row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringSearchStopsWork()
    {
        using var cancellation = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();

        // A dedicated thread cancels at once, also when the thread pool of a busy host is exhausted.
        var canceller = new Thread(() =>
        {
            started.Wait();
            cancellation.Cancel();
        });
        canceller.Start();
        try
        {
            var database = await CreateAsync(started.Set);
            await using var rows = database.Current.QuerySql("SELECT len(regexp_extract_all(v, 'a|a[a-z]*b')) AS n FROM inputs", cancellation.Token).GetAsyncEnumerator(CancellationToken.None);
            await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
        }
        finally
        {
            started.Set();
            canceller.Join();
        }
    }

    /// <summary>Creates one row with long text whose column reader runs an action.</summary>
    /// <param name="read">Action that runs when a query reads the column.</param>
    /// <returns>Database with the row.</returns>
    private static async Task<Database> CreateAsync(Action read)
    {
        const int length = 4096;
        var text = new string('a', length);
        var definition = new TableDefinition<int, int>("inputs", static key => key).WithColumn("v", _ =>
        {
            read();
            return text;
        });
        var database = new Database();
        _ = await database.WriteAsync(
            async (transaction, token) => _ = await transaction.Create(definition).InsertAsync([1], token),
            CancellationToken.None);
        return database;
    }
}
