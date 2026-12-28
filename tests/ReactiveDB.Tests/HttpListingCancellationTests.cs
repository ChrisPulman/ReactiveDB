// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation during remote listing and asynchronous enumeration.</summary>
public sealed class HttpListingCancellationTests
{
    /// <summary>First returned key.</summary>
    private const string FirstKey = "first";

    /// <summary>Maximum permitted pages for these tests.</summary>
    private const int MaximumPages = 2;

    /// <summary>Maximum wait for the signer to start.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Does not invoke the signer or send a request when listing is pre-canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledListingDoesNotRequestFirstPage()
    {
        var requests = 0;
        var signed = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        ValueTask<Uri> Resolve(string? continuation, CancellationToken token)
        {
            signed++;
            return HttpListingFixture.Address(continuation, token);
        }

        var listing = HttpObject.ListS3Async(client, Resolve, "*", MaximumPages, cancellation.Token);
        await using var enumerator = listing.GetAsyncEnumerator();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(signed).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Stops before yielding another item or fetching another page after cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationBetweenItemsStopsEnumeration()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(HttpListingFixture.Entry(FirstKey) + HttpListingFixture.Entry("second"), "next");
        });
        using var cancellation = new CancellationTokenSource();
        var listing = HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", MaximumPages, cancellation.Token);
        await using var enumerator = listing.GetAsyncEnumerator();

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current.Key).IsEqualTo(FirstKey);
        await cancellation.CancelAsync();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Propagates cancellation while the signed page address is being resolved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringAddressResolutionDoesNotSend()
    {
        var requests = 0;
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        using var cancellation = new CancellationTokenSource();

        async ValueTask<Uri> Resolve(string? continuation, CancellationToken token)
        {
            _ = started.TrySetResult(true);
            await gate.Task.WaitAsync(token);
            return await HttpListingFixture.Address(continuation, token);
        }

        var listing = HttpObject.ListS3Async(client, Resolve, "*", MaximumPages, cancellation.Token);
        await using var enumerator = listing.GetAsyncEnumerator();
        var pending = enumerator.MoveNextAsync().AsTask();
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            await cancellation.CancelAsync();
            await Assert.That(async () => await pending).Throws<OperationCanceledException>();
            await Assert.That(requests).IsEqualTo(0);
        }
        finally
        {
            await cancellation.CancelAsync();
            try
            {
                _ = await pending;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // The assertion above verifies the expected cancellation.
            }
        }
    }

    /// <summary>Honors a consumer token supplied through asynchronous enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConsumerCancellationStopsEnumeration()
    {
        var requests = 0;
        var seen = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(HttpListingFixture.Entry(FirstKey) + HttpListingFixture.Entry("second"), "next");
        });
        using var cancellation = new CancellationTokenSource();
        var listing = HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", MaximumPages, CancellationToken.None);

        await Assert.That(async () =>
        {
            await foreach (var entry in listing.WithCancellation(cancellation.Token))
            {
                _ = entry;
                seen++;
                await cancellation.CancelAsync();
            }
        }).Throws<OperationCanceledException>();
        await Assert.That(seen).IsEqualTo(1);
        await Assert.That(requests).IsEqualTo(1);
    }
}
