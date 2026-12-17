// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation even when a stream ignores its token.</summary>
public sealed class CsvCancellationTests
{
    /// <summary>Checks cancellation before an empty operation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AlreadyCancelled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        using var reader = new StringReader(string.Empty);
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(async () => await Csv.ReadAsync(reader, source.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await Csv.WriteAsync(Array.Empty<string?[]>().ToAsyncEnumerable(), writer, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks cancellation at EOF and after an output operation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledByStream()
    {
        using var source = new CancellationTokenSource();
        using var reader = new CancellingReader(source);
        await Assert.That(async () => await Csv.ReadAsync(reader, source.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        using var outputSource = new CancellationTokenSource();
        await using var writer = new CancellingWriter(outputSource);
        string?[][] rows = [["field"]];
        await Assert.That(async () => await Csv.WriteAsync(rows.ToAsyncEnumerable(), writer, outputSource.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises spans beyond the formatting scan and append boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LargeFields()
    {
        const int fieldLength = 9000;
        var plain = new string('x', fieldLength);
        string?[][] rows = [[plain, $"{plain},\"tail", string.Empty, null]];
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await Csv.WriteAsync(rows.ToAsyncEnumerable(), writer, CancellationToken.None)).IsEqualTo(1L);
        using var reader = new StringReader(writer.ToString());
        var actual = await Csv.ReadAsync(reader, CancellationToken.None).SingleAsync();
        await Assert.That(actual).IsEquivalentTo(rows[0]);
    }

    /// <summary>A reader that cancels as it reports EOF.</summary>
    /// <param name="source">Cancellation source.</param>
    private sealed class CancellingReader(CancellationTokenSource source) : TextReader
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            await source.CancelAsync();
            return 0;
        }
    }

    /// <summary>A writer that completes while requesting cancellation.</summary>
    /// <param name="source">Cancellation source.</param>
    private sealed class CancellingWriter(CancellationTokenSource source) : StringWriter(CultureInfo.InvariantCulture)
    {
        /// <inheritdoc/>
        public override Task WriteAsync(StringBuilder? value, CancellationToken cancellationToken = default) => source.CancelAsync();
    }
}
