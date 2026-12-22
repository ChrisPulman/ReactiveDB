// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks failures outside the recoverable CSV row boundary.</summary>
public sealed class CsvRecoveryBoundaryTests
{
    /// <summary>Reader-bound query with row recovery enabled.</summary>
    private const string Query = "SELECT * FROM read_csv_auto('input', header=true, ignore_errors=true)";

    /// <summary>Malformed quoting is fatal and is not reported as a rejected row.</summary>
    /// <param name="field">Malformed field.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("\"unfinished")]
    [Arguments("plain\"quote")]
    [Arguments("\"closed\"suffix")]
    [Arguments("\"escaped\"\"")]
    public async Task MalformedQuotesRemainFatal(string field)
    {
        using var reader = new StringReader($"id,name\n1,ok\n2,{field}");
        var rejects = new List<CsvReject>();
        await Assert.That(async () => await reader.QueryCsvWithRejectsAsync(Query, rejects.Add, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(rejects.Count).IsEqualTo(0);
    }

    /// <summary>Invalid SQL cannot be treated as a recoverable CSV row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidSqlRemainsFatal()
    {
        using var reader = new StringReader("id\n1\n");
        var rejects = new List<CsvReject>();
        const string sql = "SELECT * FROM read_csv_auto('input', header=true, ignore_errors=true) WHERE (";
        await Assert.That(async () => await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(rejects.Count).IsEqualTo(0);
    }

    /// <summary>Reader failures during sampling or replay propagate without reject reports.</summary>
    /// <param name="afterSample">Whether to fail after providing a complete detection sample.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReaderFailureRemainsFatal(bool afterSample)
    {
        const int sampleRows = 32_766;
        var prefix = afterSample ? $"id\n{string.Concat(Enumerable.Repeat("1\n", sampleRows))}1" : string.Empty;
        using var reader = new FailingReader(prefix);
        var rejects = new List<CsvReject>();
        await Assert.That(async () => await reader.QueryCsvWithRejectsAsync(Query, rejects.Add, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
        await Assert.That(rejects.Count).IsEqualTo(0);
    }

    /// <summary>Returns a finite prefix and then simulates a reader failure.</summary>
    /// <param name="prefix">Text returned before the failure.</param>
    private sealed class FailingReader(string prefix) : StringReader(prefix)
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer, cancellationToken);
            return count == 0 ? throw new IOException("Injected reader failure.") : count;
        }
    }
}
