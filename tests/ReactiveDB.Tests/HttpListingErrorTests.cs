// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks listing request and signer failures redact private addresses and opaque tokens.</summary>
public sealed class HttpListingErrorTests
{
    /// <summary>Pattern selecting all listed objects.</summary>
    private const string Pattern = "*";

    /// <summary>Private signing token.</summary>
    private const string Secret = "private-signature-token";

    /// <summary>Opaque continuation token.</summary>
    private const string Continuation = "private-next-token";

    /// <summary>Maximum allowed pages for the fixtures.</summary>
    private const int Pages = 3;

    /// <summary>Trusted signed page address.</summary>
    private static readonly Uri Signed = new($"https://example.invalid/bucket?signature={Secret}");

    /// <summary>Transport, IO and timeout failures expose no signed request information.</summary>
    /// <param name="kind">Failure selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task RequestFailuresAreSanitized(int kind)
    {
        using var client = HttpFixture.Client(_ => throw Failure(kind));
        var error = await Assert.That(async () => await HttpObject.ListS3Async(client, Address, Pattern, Pages, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await CheckAsync(error!);
    }

    /// <summary>Signer callback failures are sanitized without issuing a request.</summary>
    /// <param name="kind">Signer failure selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task SignerExceptionsAreSanitized(int kind)
    {
        var requested = false;
        using var client = HttpFixture.Client(_ =>
        {
            requested = true;
            return HttpListingFixture.Page(string.Empty);
        });
        var error = await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            (_, _) => ValueTask.FromException<Uri>(Failure(kind)),
            Pattern,
            Pages,
            CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await CheckAsync(error!);
        await Assert.That(requested).IsFalse();
    }

    /// <summary>Invalid callback URLs are sanitized rather than treated as initial API argument failures.</summary>
    /// <param name="url">Invalid signer result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("relative?signature=private-signature-token")]
    [Arguments("http://example.invalid/?signature=private-signature-token")]
    [Arguments("https://user:private-signature-token@example.invalid/bucket")]
    [Arguments("https://example.invalid/bucket#private-signature-token")]
    public async Task InvalidSignerUrlsAreSanitized(string? url)
    {
        var requested = false;
        using var client = HttpFixture.Client(_ =>
        {
            requested = true;
            return HttpListingFixture.Page(string.Empty);
        });
        var result = url is null ? null! : new Uri(url, UriKind.RelativeOrAbsolute);
        var error = await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            (_, _) => ValueTask.FromResult(result),
            Pattern,
            Pages,
            CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await CheckAsync(error!);
        await Assert.That(requested).IsFalse();
    }

    /// <summary>A later request failure cannot reveal the opaque continuation token from the prior valid page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterPageFailureRedactsContinuation()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return requests == 1 ? HttpListingFixture.Page(string.Empty, Continuation) : throw new HttpRequestException(Continuation);
        });
        var error = await Assert.That(async () => await HttpObject.ListS3Async(client, Address, Pattern, Pages, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await CheckAsync(error!);
        const int expectedRequests = 2;
        await Assert.That(requests).IsEqualTo(expectedRequests);
    }

    /// <summary>Supplies a trusted signed address without network access.</summary>
    /// <param name="continuation">Opaque page token.</param>
    /// <param name="token">Caller cancellation.</param>
    /// <returns>Signed page address.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<Uri> Address(string? continuation, CancellationToken token) => ValueTask.FromResult(Signed);

    /// <summary>Creates a transport-shaped failure containing the private signed address.</summary>
    /// <param name="kind">Failure selector.</param>
    /// <returns>Private failure.</returns>
    private static Exception Failure(int kind) => kind switch
    {
        0 => new HttpRequestException(Signed.ToString()),
        1 => new IOException(Signed.ToString()),
        _ => new TaskCanceledException(Signed.ToString()),
    };

    /// <summary>Checks no sensitive exception details escape.</summary>
    /// <param name="error">Public sanitized failure.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(InvalidDataException error)
    {
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.Message.Contains(Secret, StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains(Continuation, StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("example.invalid", StringComparison.Ordinal)).IsFalse();
    }
}
