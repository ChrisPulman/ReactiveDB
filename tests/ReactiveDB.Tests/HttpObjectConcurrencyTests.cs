// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent concurrent HTTP range reads with deliberately reversed completion.</summary>
public sealed class HttpObjectConcurrencyTests
{
    /// <summary>Advertised object length.</summary>
    private const int Total = 8;

    /// <summary>Offset of the first delayed request.</summary>
    private const int FirstOffset = 1;

    /// <summary>Offset of the second delayed request.</summary>
    private const int SecondOffset = 5;

    /// <summary>Number of requested bytes per independent buffer.</summary>
    private const int Width = 2;

    /// <summary>Starts overlapping ranges and completes the later request before releasing the first.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReversedCompletionPreservesIndependentBuffers()
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var token = deadline.Token;
        using var handler = new OverlappingHandler();
        using var client = HttpFixture.Client(handler);
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Total, token);
        var firstBuffer = new byte[Width];
        var secondBuffer = new byte[Width];
        var first = source.ReadAsync(FirstOffset, firstBuffer, token).AsTask();
        var second = source.ReadAsync(SecondOffset, secondBuffer, token).AsTask();
        try
        {
            await handler.FirstEntered.Task.WaitAsync(token);
            await handler.SecondEntered.Task.WaitAsync(token);
            await Assert.That(first.IsCompleted).IsFalse();
            await Assert.That(second.IsCompleted).IsFalse();
            handler.ReleaseSecond();
            await Assert.That(await second).IsEqualTo(Width);
            await Assert.That(first.IsCompleted).IsFalse();
            await Assert.That(secondBuffer.AsSpan().SequenceEqual("fg"u8)).IsTrue();
            await Assert.That(firstBuffer.AsSpan().SequenceEqual(new byte[Width])).IsTrue();
            handler.ReleaseFirst();
            await Assert.That(await first).IsEqualTo(Width);
            await Assert.That(firstBuffer.AsSpan().SequenceEqual("bc"u8)).IsTrue();
            await Assert.That(secondBuffer.AsSpan().SequenceEqual("fg"u8)).IsTrue();
            await Assert.That(handler.FirstRange).IsEqualTo("bytes=1-2");
            await Assert.That(handler.SecondRange).IsEqualTo("bytes=5-6");
            await Assert.That(handler.FirstMatch).IsEqualTo("\"v1\"");
            await Assert.That(handler.SecondMatch).IsEqualTo("\"v1\"");
        }
        finally
        {
            handler.ReleaseFirst();
            handler.ReleaseSecond();
            await Task.WhenAll(first, second);
        }
    }

    /// <summary>Coordinates two requests independently using asynchronous gates rather than timing.</summary>
    [System.Diagnostics.DebuggerDisplay("Overlapping range handler")]
    private sealed class OverlappingHandler : HttpMessageHandler
    {
        /// <summary>Gate blocking completion of the first range.</summary>
        private readonly TaskCompletionSource<bool> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gate blocking completion of the second range.</summary>
        private readonly TaskCompletionSource<bool> _second = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the first request-arrival notification.</summary>
        internal TaskCompletionSource<bool> FirstEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the second request-arrival notification.</summary>
        internal TaskCompletionSource<bool> SecondEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the first requested range.</summary>
        internal string? FirstRange { get; private set; }

        /// <summary>Gets the second requested range.</summary>
        internal string? SecondRange { get; private set; }

        /// <summary>Gets the first request's object-version precondition.</summary>
        internal string? FirstMatch { get; private set; }

        /// <summary>Gets the second request's object-version precondition.</summary>
        internal string? SecondMatch { get; private set; }

        /// <summary>Allows the first range to complete.</summary>
        internal void ReleaseFirst() => _ = _first.TrySetResult(true);

        /// <summary>Allows the second range to complete.</summary>
        internal void ReleaseSecond() => _ = _second.TrySetResult(true);

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var range = request.Headers.Range?.ToString();
            if (range == "bytes=0-0")
            {
                return HttpFixture.Partial(0, Total, "a"u8.ToArray());
            }

            if (range == "bytes=1-2")
            {
                FirstRange = range;
                FirstMatch = request.Headers.IfMatch.ToString();
                _ = FirstEntered.TrySetResult(true);
                _ = await _first.Task.WaitAsync(cancellationToken);
                return HttpFixture.Partial(FirstOffset, Total, "bc"u8.ToArray());
            }

            SecondRange = range;
            SecondMatch = request.Headers.IfMatch.ToString();
            _ = SecondEntered.TrySetResult(true);
            _ = await _second.Task.WaitAsync(cancellationToken);
            return HttpFixture.Partial(SecondOffset, Total, "fg"u8.ToArray());
        }
    }
}
