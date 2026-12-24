// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks publication and published-read argument validation.</summary>
public sealed class HttpExportArgumentTests
{
    /// <summary>Positive object size limit.</summary>
    private const long MaximumBytes = 1024;

    /// <summary>Rejects null publication arguments through public and internal overloads.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishRejectsNullArguments()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await using var source = new MemoryStream();
        await Assert.That(async () => await HttpObject.PublishAsync(client, null!, HttpExportHandler.Manifest, source, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.PublishAsync(client, HttpExportHandler.Data, null!, source, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, null!, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.PublishAsync(null!, HttpExportHandler.Data, HttpExportHandler.Manifest, source, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.PublishAsync(null!, HttpExportHandler.Manifest, source, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.PublishAsync(HttpExportHandler.Data, null!, source, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.PublishAsync(HttpExportHandler.Data, HttpExportHandler.Manifest, null!, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(requests).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects null published-read arguments through public and internal overloads.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OpenRejectsNullArguments()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(client, null!, HttpExportHandler.Manifest, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(client, HttpExportHandler.Data, null!, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.OpenPublishedAsync(null!, HttpExportHandler.Data, HttpExportHandler.Manifest, MaximumBytes, CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.OpenPublishedAsync(null!, HttpExportHandler.Manifest, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.OpenPublishedAsync(HttpExportHandler.Data, null!, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Both addresses are validated before reading input or sending a request.</summary>
    /// <param name="address">Invalid URI.</param>
    /// <param name="data">Whether it is the data address.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("relative/path", true)]
    [Arguments("relative/path", false)]
    [Arguments("http://example.invalid/data", true)]
    [Arguments("http://example.invalid/data", false)]
    [Arguments("https://user@example.invalid/data", true)]
    [Arguments("https://user@example.invalid/data", false)]
    [Arguments("https://example.invalid/data#fragment", true)]
    [Arguments("https://example.invalid/data#fragment", false)]
    [Arguments("file:///tmp/data", true)]
    [Arguments("file:///tmp/data", false)]
    public async Task InvalidAddressesAreRejected(string address, bool data)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await using var source = new MemoryStream([1]);
        var invalid = new Uri(address, UriKind.RelativeOrAbsolute);
        var dataAddress = data ? invalid : HttpExportHandler.Data;
        var manifestAddress = data ? HttpExportHandler.Manifest : invalid;
        await Assert.That(async () => await HttpObject.PublishAsync(client, dataAddress, manifestAddress, source, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(client, dataAddress, manifestAddress, MaximumBytes, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.PublishAsync(dataAddress, manifestAddress, source, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(dataAddress, manifestAddress, MaximumBytes, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(source.Position).IsEqualTo(0L);
        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>The data and manifest paths must differ even when their query strings differ.</summary>
    /// <param name="differentQuery">Whether the two queries differ.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SamePathIsRejected(bool differentQuery)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await using var source = new MemoryStream([1]);
        var data = new Uri("https://example.invalid/object?version=one");
        var manifest = differentQuery ? new Uri("https://example.invalid/object?version=two") : data;
        await Assert.That(async () => await HttpObject.PublishAsync(client, data, manifest, source, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(client, data, manifest, MaximumBytes, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.PublishAsync(data, manifest, source, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(data, manifest, MaximumBytes, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(source.Position).IsEqualTo(0L);
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects unreadable source streams before any request is made.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnreadableSourceIsRejected()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        var source = new MemoryStream();
        await source.DisposeAsync();
        await Assert.That(async () => await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.PublishAsync(HttpExportHandler.Data, HttpExportHandler.Manifest, source, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects negative declared lengths without consuming the source.</summary>
    /// <param name="length">Invalid length.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(long.MinValue)]
    public async Task NegativeLengthIsRejected(long length)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await using var source = new MemoryStream([1]);
        await Assert.That(async () => await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, length, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await HttpObject.PublishAsync(HttpExportHandler.Data, HttpExportHandler.Manifest, source, length, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(source.Position).IsEqualTo(0L);
        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects nonpositive published-read byte limits without a request.</summary>
    /// <param name="maximum">Invalid limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(long.MinValue)]
    public async Task NonpositiveMaximumIsRejected(long maximum)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, maximum, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await HttpObject.OpenPublishedAsync(HttpExportHandler.Data, HttpExportHandler.Manifest, maximum, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(requests).IsEqualTo(0);
    }
}
