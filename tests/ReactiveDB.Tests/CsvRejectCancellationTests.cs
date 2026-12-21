// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation requested by a CSV reject observer.</summary>
public sealed class CsvRejectCancellationTests
{
    /// <summary>Observes either token when the callback cancels during a rejected row.</summary>
    /// <param name="cancelMethodToken">Whether to cancel the query token instead of the enumeration token.</param>
    /// <param name="lastRow">Whether the rejected row is the final row.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task CallbackCancellation(bool cancelMethodToken, bool lastRow)
    {
        const string sql = "SELECT * FROM read_csv_auto('input', header=true, columns={'id':'INTEGER'}, ignore_errors=true)";
        using var reader = new StringReader(lastRow ? "id\n1\nbad\n" : "id\n1\nbad\n2\n");
        using var methodCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        var rejected = 0;
        var rows = reader.QueryCsvWithRejectsAsync(
            sql,
            _ =>
            {
                rejected++;
                (cancelMethodToken ? methodCancellation : enumerationCancellation).Cancel();
            },
            methodCancellation.Token);

        await Assert.That(async () => await rows.ToArrayAsync(enumerationCancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(rejected).IsEqualTo(1);
        await Assert.That(reader.Read()).IsEqualTo(-1);
    }
}
