// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks remote COPY decoding and transfer grammar with untrusted locations.</summary>
public sealed class SqlTransferRemoteCoverageTests
{
    /// <summary>Format inference takes only an absolute URL path.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FormatHintRejectsRelativeLocationsAndDropsCredentials()
    {
        await Assert.That(SqlRemoteLocation.FormatHint("https://user:secret@example.test/input.csv?token=secret#fragment")).IsEqualTo("/input.csv");
        await Assert.That(SqlRemoteLocation.FormatHint("input.csv?token=secret")).IsEqualTo(string.Empty);
    }

    /// <summary>Plain remote CSV reads all rows and rejects a malformed later record.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PlainRemoteCsvChecksRecordWidth()
    {
        var options = SqlTransferOptions.For(SqlTransferFormat.Csv);
        var valid = new RemoteAccess("id\n11\n12\n");
        var rows = await SqlTransferFiles.ReadRemoteAsync(valid, "https://example.test/input.csv", ["id"], [], options, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo("11");
        await Assert.That(rows[1]["id"]).IsEqualTo("12");
        var invalid = new RemoteAccess("id\n11\n12,extra\n");
        await Assert.That(async () => await SqlTransferFiles.ReadRemoteAsync(invalid, "https://example.test/input.csv", ["id"], [], options, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Independent query and consumer cancellation apply to the remote JSON cursor.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RemoteJsonHonorsConsumerCancellation()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var input = new RemoteAccess("{\"id\":1}\n{\"id\":2}\n");
        var options = SqlTransferOptions.For(SqlTransferFormat.Json);
        var rows = SqlTransferFiles.ReadRemoteAsync(input, "https://example.test/rows.json", ["id"], [], options, query.Token);
        var complete = await rows.ToArrayAsync(consumer.Token);
        const int expected = 2;
        await Assert.That(complete.Length).IsEqualTo(expected);
        await Assert.That(complete[1]["id"]).IsEqualTo((long)expected);
        await using var reader = rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(reader.Current["id"]).IsEqualTo(1L);
        await consumer.CancelAsync();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Large valid path lists retain escapes and duplicates while invalid directions fail.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinearGrammarPreservesLongPathLists()
    {
        const int count = 4096;
        var literals = string.Join(',', Enumerable.Repeat("'it''s.csv'", count));
        var paths = SqlTransfer.PathsOf(SqlTransfer.Parse($"COPY target FROM [{literals}]"));
        await Assert.That(paths.Length).IsEqualTo(count);
        await Assert.That(Array.TrueForAll(paths, static path => path == "it's.csv")).IsTrue();
        await Assert.That(SqlTransfer.Owns("COPY target FROM 'input.csv'")).IsTrue();
        await Assert.That(SqlTransfer.Owns("SELECT 1")).IsFalse();
        await Assert.That(() => SqlTransfer.Parse($"COPY target TO [{literals}]")).Throws<FormatException>();
        await Assert.That(static () => SqlTransfer.Parse("COPY target FROM 'unterminated")).Throws<FormatException>();
    }

    /// <summary>Supplies immutable bytes through an independently positioned remote stream.</summary>
    /// <param name="text">Remote CSV content.</param>
    private sealed class RemoteAccess(string text) : ISqlRemoteFileAccess, ISqlRemoteFile
    {
        /// <inheritdoc/>
        public long MaxPublicationBytes => long.MaxValue;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask<ISqlRemoteFile> OpenAsync(string location, CancellationToken cancellationToken) => ValueTask.FromResult<ISqlRemoteFile>(this);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Stream OpenRead() => new MemoryStream(Encoding.UTF8.GetBytes(text), writable: false);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask PublishAsync(string location, Stream source, long length, CancellationToken cancellationToken) => ValueTask.FromException(new NotSupportedException("Read-only fixture."));
    }
}
