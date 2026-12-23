// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and ownership during batched ORC reads.</summary>
public sealed class OrcBatchCancellationTests
{
    /// <summary>Encoded single-column stripe footer.</summary>
    private const string StripeFooter = "0A060801100118021202080012020800";

    /// <summary>Independently encoded ORC file containing two single-row stripes.</summary>
    private const string TwoStripes = $"4F5243FF54{StripeFooter}FF56{StripeFooter}1A0A080310001802201028011A0A081510001802201028012208080C1201011A01762202080330020828100004";

    /// <summary>Pre-cancellation of either independent token prevents enumeration.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreCanceled(bool cancelCall)
    {
        await using var stream = CreateStream();
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await (cancelCall ? call : enumeration).CancelAsync();
        await Assert.That(async () => await OrcFile.ReadBatchesAsync(stream, call.Token).ToArrayAsync(enumeration.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Canceling either independent token after the first batch stops before the next stripe.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancelBetweenStripes(bool cancelCall)
    {
        await using var stream = CreateStream();
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var batches = OrcFile.ReadBatchesAsync(stream, call.Token).GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.RowCount).IsEqualTo(1);
        await (cancelCall ? call : enumeration).CancelAsync();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Distinct active call and enumeration tokens permit all stripes to complete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentTokensComplete()
    {
        await using var stream = CreateStream();
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var batches = OrcFile.ReadBatchesAsync(stream, call.Token).GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.RowCount).IsEqualTo(1);
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(batches.Current.RowCount).IsEqualTo(1);
        await Assert.That(await batches.MoveNextAsync()).IsFalse();
        await Assert.That(call.IsCancellationRequested).IsFalse();
        await Assert.That(enumeration.IsCancellationRequested).IsFalse();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Disposing after the first batch leaves the source open for a fresh complete read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        const int stripeCount = 2;
        await using var stream = CreateStream();
        await using (var batches = OrcFile.ReadBatchesAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await batches.MoveNextAsync()).IsTrue();
            await Assert.That(batches.Current.RowCount).IsEqualTo(1);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var reread = await OrcFile.ReadBatchesAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(reread.Length).IsEqualTo(stripeCount);
        await Assert.That(reread[0].RowCount).IsEqualTo(1);
        await Assert.That(reread[1].RowCount).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates a fresh seekable two-stripe source.</summary>
    /// <returns>Encoded ORC stream.</returns>
    private static MemoryStream CreateStream() => new(Convert.FromHexString(TwoStripes));
}
