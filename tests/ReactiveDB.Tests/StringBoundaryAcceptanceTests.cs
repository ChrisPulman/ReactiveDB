// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded scalar execution and recovery of exact string data.</summary>
public sealed class StringBoundaryAcceptanceTests
{
    /// <summary>Rejects a late field or an exhausted operation budget on the first read.</summary>
    /// <param name="expression">Failing expression.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("format('prefix {} {oops}', 'ok', 2)", "Cannot mix automatic and positional format fields.")]
    [Arguments("printf('prefix %s %q', 'ok', 2)", "Invalid PRINTF conversion.")]
    [Arguments("format('{} {:1000001}', 'ok', 2)", "Invalid format specification.")]
    [Arguments("printf('%s %1000001d', 'ok', 2)", "PRINTF width or precision exceeds its limit.")]
    [Arguments("regexp_matches(repeat('a', 1024), '(a+)+b')", "Invalid or excessively complex column-name pattern.")]
    public async Task RejectsBeforeFirstRow(string expression, string message)
    {
        var sql = $"SELECT 'visible' AS prefix, {expression} AS result";
        var error = await Assert.That(async () =>
        {
            await using var cursor = new Database().Current.QuerySql(sql, CancellationToken.None).GetAsyncEnumerator();
            _ = await cursor.MoveNextAsync();
        }).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Standalone scalar readers still enforce limits outside an active query scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StandaloneFormatLimits()
    {
        var format = SqlStringFormat.Bind<int>([static _ => "prefix {:1000001}", static _ => "text"]);
        var printf = SqlPrintf.Bind<int>([static _ => "prefix %1000001s", static _ => "text"]);
        await Assert.That(() => format(0)).Throws<FormatException>().WithMessage("Invalid format specification.");
        await Assert.That(() => printf(0)).Throws<FormatException>().WithMessage("PRINTF width or precision exceeds its limit.");
    }

    /// <summary>Cancel from the final argument reader after evaluation has started, before the budget can fail.</summary>
    /// <param name="name">Bound scalar.</param>
    /// <param name="input">First argument.</param>
    /// <param name="argument">Final argument.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("format", "{:1000001}", "a")]
    [Arguments("printf", "%1000001s", "a")]
    [Arguments("regexp_matches", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "(a+)+b")]
    public async Task CancellationDuringEvaluation(string name, string input, string argument)
    {
        using var cancellation = new CancellationTokenSource();
        List<Func<int, object?>> arguments = [_ => input, _ =>
        {
            cancellation.Cancel();
            return argument;
        }];
        var read = name switch
        {
            "format" => SqlStringFormat.Bind(arguments),
            "printf" => SqlPrintf.Bind(arguments),
            _ => SqlRegex.Bind("REGEXP_MATCHES", arguments)!,
        };
        var source = Enumerable.Range(0, 1).ToAsyncEnumerable().Select(index =>
            (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["result"] = read(index) });
        var rows = SqlQueryScope.Apply($"SELECT {name}(v, arg)", source, null, cancellation.Token);
        await Assert.That(async () => await rows.SingleAsync()).Throws<OperationCanceledException>();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
    }

    /// <summary>Preserves combining marks, astral scalars, embedded zeroes and invalid UTF-8 bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactBytesAfterRecovery()
    {
        const string text = "e\u0301é😀中";
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "strings.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE strings (s VARCHAR, b BLOB)", token);
                _ = await db.ExecuteSqlAsync($"INSERT INTO strings VALUES ('{text}', unhex('00FF80C32800'))", token);
                await db.CheckpointAsync(token);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            var row = await recovered.Current.QuerySql("SELECT s, encode(s) AS encoded, b FROM strings", token).SingleAsync();
            await Assert.That(row["s"]).IsEqualTo(text);
            await Assert.That(((Blob)row["encoded"]!).Bytes.SequenceEqual("e\u0301é😀中"u8)).IsTrue();
            await Assert.That(Convert.ToHexString(((Blob)row["b"]!).Bytes)).IsEqualTo("00FF80C32800");
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
