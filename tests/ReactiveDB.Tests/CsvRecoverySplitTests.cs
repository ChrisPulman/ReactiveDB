// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recovery while a fragmented CSV input crosses the sampling boundary.</summary>
public sealed class CsvRecoverySplitTests
{
    /// <summary>Accepted row count.</summary>
    private const int ExpectedRows = 2;

    /// <summary>Last accepted identifier.</summary>
    private const int LastId = 2;

    /// <summary>Replays a quoted field spanning the sample and continues past a conversion reject.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FragmentedQuotedFieldAcrossSample_RecoversFollowingRecords()
    {
        const long rejectedRecord = 2;
        const int minimumReads = 2;
        const int padding = 70_000;
        const string sql = "SELECT * FROM read_csv_auto('input', header=true, sep=';', columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true)";
        var name = $"{new string('x', padding)}\r\nend;quoted";
        var text = $"id;name\r\nbad;rejected\r\n1;\"{name}\"\r\n2;after\r\n";
        var rejects = new List<CsvReject>();
        using var reader = new FragmentedReader(text);

        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo(name);
        await Assert.That(rows[1]["id"]).IsEqualTo(LastId);
        await Assert.That(rows[1]["name"]).IsEqualTo("after");
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(rejectedRecord);
        await Assert.That(reader.SuccessfulReads).IsGreaterThan(minimumReads);
    }

    /// <summary>Limits each read to a small fragment regardless of the requested buffer size.</summary>
    /// <param name="text">Complete CSV input.</param>
    private sealed class FragmentedReader(string text) : StringReader(text)
    {
        /// <summary>Gets the number of nonempty reads.</summary>
        internal int SuccessfulReads { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            const int fragmentSize = 127;
            const int sampleSize = 65_536;
            if (SuccessfulReads * fragmentSize >= sampleSize)
            {
                await Task.Yield();
            }

            var count = await base.ReadAsync(buffer[..Math.Min(buffer.Length, fragmentSize)], cancellationToken);
            if (count > 0)
            {
                SuccessfulReads++;
            }

            return count;
        }
    }
}
