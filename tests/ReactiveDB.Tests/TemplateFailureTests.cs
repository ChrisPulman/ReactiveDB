// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that a template with a valid beginning and an invalid later field publishes nothing (STRINGS-15).</summary>
public sealed class TemplateFailureTests
{
    /// <summary>The first row is never delivered, and a write that uses the template changes nothing.</summary>
    /// <param name="call">Call whose first field is valid.</param>
    /// <param name="message">Exact diagnostic of the later field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("format('ok {} {', 'x')", "Unmatched format brace.")]
    [Arguments("format('ok {} }', 'x')", "Unmatched format brace.")]
    [Arguments("format('ok {} {}', 'x')", "Format argument index is out of range.")]
    [Arguments("format('ok {} {1}', 'x', 'y')", "Cannot mix automatic and positional format fields.")]
    [Arguments("format('ok {0} {name}', 'x')", "Invalid format argument index.")]
    [Arguments("format('ok {} {:q}', 'x', 1)", "Unsupported format type.")]
    [Arguments("format('ok {} {:d}', 'x', 'y')", "A numeric format requires a numeric argument.")]
    [Arguments("format('ok {} {:.f}', 'x', 1)", "Missing precision.")]
    [Arguments("printf('ok %s %', 'x')", "Invalid PRINTF conversion.")]
    [Arguments("printf('ok %s %q', 'x', 1)", "Invalid PRINTF conversion.")]
    [Arguments("printf('ok %s %s', 'x')", "PRINTF argument index is out of range.")]
    [Arguments("printf('ok %s %d', 'x', 'y')", "PRINTF numeric conversion requires a number.")]
    public async Task LaterFieldFailsBeforeOutput(string call, string message)
    {
        var token = CancellationToken.None;
        var database = new Database();
        var delivered = 0;
        var error = await Assert.That(async () =>
        {
            await foreach (var row in database.Current.QuerySql($"SELECT 1 AS id, {call} AS v", token))
            {
                delivered += row.Count;
            }
        }).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
        await Assert.That(delivered).IsEqualTo(0);

        _ = await database.ExecuteSqlAsync("CREATE TABLE output (id INTEGER PRIMARY KEY, v VARCHAR)", token);
        var snapshot = database.Current;
        foreach (var write in new[] { $"INSERT INTO output VALUES (1, 'valid'), (2, {call})", $"CREATE TABLE copied AS SELECT {call} AS v" })
        {
            var rejected = await Assert.That(async () => await database.ExecuteSqlAsync(write, token)).Throws<FormatException>();
            await Assert.That(rejected!.Message).IsEqualTo(message);
            await Assert.That(database.Current).IsSameReferenceAs(snapshot);
        }
    }
}
