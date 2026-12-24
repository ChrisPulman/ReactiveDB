// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks history enumeration owns independent streams and detached JSON payloads.</summary>
public sealed class DeltaHistoryReplayTests
{
    /// <summary>First version deliberately using multiple digits.</summary>
    private const long Version = 123;

    /// <summary>Invariant version resource path.</summary>
    private const string LogPath = "_delta_log/00000000000000000123.json";

    /// <summary>Gets one commit with nested metadata and a non-ASCII untrusted data path.</summary>
    private static ReadOnlySpan<byte> Content => """
        {"commitInfo":{"operation":"WRITE","operationParameters":{"mode":"Append"},"operationMetrics":{"numFiles":"1"}}}
        {"add":{"path":"İ/part.parquet","dataChange":true}}
        """u8;

    /// <summary>Repeated and concurrent traversals of one history enumerable open independent streams and preserve metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SummaryEnumerationIsIndependentAndCultureInvariant()
    {
        var opened = new ConcurrentBag<MemoryStream>();
        var paths = new ConcurrentBag<string>();
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            var sequence = DeltaLakeHistory.ReadAsync(Version, Version, Resolve, CancellationToken.None);
            var first = await sequence.SingleAsync();
            var repeated = await sequence.SingleAsync();
            var concurrent = await Task.WhenAll(Task.Run(async () => await sequence.SingleAsync()), Task.Run(async () => await sequence.SingleAsync()));
            foreach (var commit in new[] { first, repeated, concurrent[0], concurrent[1] })
            {
                await Assert.That(commit.Version).IsEqualTo(Version);
                await Assert.That(commit.Operation).IsEqualTo("WRITE");
                await Assert.That(commit.OperationParameters!.Value.GetProperty("mode").GetString()).IsEqualTo("Append");
                await Assert.That(commit.OperationMetrics!.Value.GetProperty("numFiles").GetString()).IsEqualTo("1");
            }

            foreach (var path in paths)
            {
                await Assert.That(path).IsEqualTo(LogPath);
            }

            foreach (var stream in opened)
            {
                await Assert.That(stream.CanRead).IsFalse();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            paths.Add(path);
            var stream = new MemoryStream(Content.ToArray());
            opened.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    /// <summary>Action JSON remains usable after independent enumerators and their resolver streams are disposed.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ActionPayloadsRemainDetachedAcrossReplay()
    {
        var sequence = DeltaLakeHistory.ReadActionsAsync(Version, Version, Resolve, CancellationToken.None);
        var first = await sequence.ToArrayAsync();
        var repeated = await sequence.ToArrayAsync();
        const int actionCount = 2;
        await Assert.That(first.Length).IsEqualTo(actionCount);
        await Assert.That(repeated.Length).IsEqualTo(actionCount);
        await Assert.That(first[1].Path).IsEqualTo("İ/part.parquet");
        await Assert.That(first[0].Value.GetProperty("operationParameters").GetProperty("mode").GetString()).IsEqualTo("Append");
        await Assert.That(first[1].Value.GetProperty("path").GetString()).IsEqualTo(repeated[1].Value.GetProperty("path").GetString());

        static ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return path == LogPath
                ? ValueTask.FromResult<Stream>(new MemoryStream(Content.ToArray()))
                : throw new InvalidOperationException("Unexpected resource.");
        }
    }
}
