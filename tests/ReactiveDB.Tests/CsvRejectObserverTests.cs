// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the CSV reject observer contract.</summary>
public sealed class CsvRejectObserverTests
{
    /// <summary>Query with an explicit integer schema.</summary>
    private const string StrictQuery = "SELECT * FROM read_csv('input', header=true, columns={'id':'INTEGER'})";

    /// <summary>Rejects missing arguments at the observer overload boundary.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        using var reader = new StringReader("id\n1\n");
        Action<CsvReject> observer = static _ => { };
        await Assert.That(() => CsvQueryExtensions.QueryCsvWithRejectsAsync(null!, StrictQuery, observer, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvWithRejectsAsync(null!, observer, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvWithRejectsAsync(StrictQuery, (Action<CsvReject>)null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Propagates an observer exception even when malformed rows are ignored.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ObserverFormatExceptionEscapesIgnoreErrors()
    {
        const string sql = "SELECT * FROM read_csv('input', header=true, columns={'id':'INTEGER'}, ignore_errors=true)";
        using var reader = new StringReader("id\ninvalid\n1\n");
        var expected = new FormatException("observer failure");
        var error = await Assert.ThrowsAsync<FormatException>(async () => await reader.QueryCsvWithRejectsAsync(sql, _ => throw expected, CancellationToken.None).ToArrayAsync());
        await Assert.That(error).IsSameReferenceAs(expected);
    }

    /// <summary>An observer alone does not enable recovery from malformed data.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ObserverDoesNotEnableIgnoreErrors()
    {
        using var reader = new StringReader("id\ninvalid\n1\n");
        var calls = 0;
        await Assert.That(async () => await reader.QueryCsvWithRejectsAsync(StrictQuery, _ => calls++, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Stopping after one accepted row does not report later invalid values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsReportingOnEarlyDisposal()
    {
        using var reader = new StringReader("id\nbad\n1\ninvalid\n");
        const string sql = "SELECT * FROM read_csv('input', header=true, columns={'id':'INTEGER'}, ignore_errors=true)";
        var rejects = new List<CsvReject>();
        var first = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).FirstAsync();
        await Assert.That(first["id"]).IsEqualTo(1);
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(reader.Peek()).IsEqualTo(-1);
    }
}
