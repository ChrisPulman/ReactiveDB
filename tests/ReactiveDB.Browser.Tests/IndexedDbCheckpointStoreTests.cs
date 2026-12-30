// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using ReactiveDB.Browser;

namespace ReactiveDB.Browser.Tests;

/// <summary>Portable tests of the managed interop boundary.</summary>
public sealed class IndexedDbCheckpointStoreTests
{
    /// <summary>Image storage key.</summary>
    private const string ImageKey = "image";

    /// <summary>Small publication payload.</summary>
    private static readonly byte[] Payload = [1];

    /// <summary>Rejects missing application bindings before accessing storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingBindings()
    {
        await Assert.That(static () => new IndexedDbCheckpointStore(null!, static (_, _) => Task.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => new IndexedDbCheckpointStore(static _ => Task.FromResult(string.Empty), null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects invalid storage keys before invoking application bindings.</summary>
    /// <param name="name">Invalid storage key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task RejectsInvalidKeys(string? name)
    {
        var calls = 0;
        var store = new IndexedDbCheckpointStore(
            _ =>
            {
                calls++;
                return Task.FromResult(string.Empty);
            },
            (_, _) =>
            {
                calls++;
                return Task.CompletedTask;
            });
        await Assert.That(async () => await store.ReadAsync(name!, default)).Throws<ArgumentException>();
        await Assert.That(async () => await store.WriteAsync(name!, Payload, default)).Throws<ArgumentException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Reads missing and present images and encodes complete writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EncodesAndDecodesImages()
    {
        var encoded = string.Empty;
        var readName = string.Empty;
        var writeName = string.Empty;
        var store = new IndexedDbCheckpointStore(
            name =>
            {
                readName = name;
                return Task.FromResult(encoded);
            },
            (name, image) =>
            {
                writeName = name;
                encoded = image;
                return Task.CompletedTask;
            });
        await Assert.That(await store.ReadAsync("missing", default)).IsNull();
        byte[] bytes = [0, 1, 128, 255];
        await store.WriteAsync(ImageKey, bytes, default);
        await Assert.That(writeName).IsEqualTo(ImageKey);
        await Assert.That(encoded).IsEqualTo(Convert.ToBase64String(bytes));
        var restored = await store.ReadAsync(ImageKey, default);
        await Assert.That(readName).IsEqualTo(ImageKey);
        await Assert.That(restored!.SequenceEqual(bytes)).IsTrue();
        encoded = "invalid base64";
        await Assert.That(async () => await store.ReadAsync("bad", default)).Throws<FormatException>();
    }

    /// <summary>Exchanges the revisions with the storage module and keeps them away from the image.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExchangesRevisions()
    {
        var stored = ":";
        var store = new IndexedDbCheckpointStore(
            _ => Task.FromResult(stored),
            (_, image) =>
            {
                stored = image;
                return Task.CompletedTask;
            });
        var absent = await store.ReadVersionedAsync(ImageKey, default);
        await Assert.That(absent.Image).IsNull();
        await Assert.That(absent.Revision).IsEqualTo(string.Empty);
        await Assert.That(await store.ReadAsync(ImageKey, default)).IsNull();
        var first = await store.WriteVersionedAsync(ImageKey, Payload, absent.Revision, default);
        await Assert.That(stored).IsEqualTo($":{first}:AQ==");
        var second = await store.WriteVersionedAsync(ImageKey, Payload, first, default);
        await Assert.That(second).IsNotEqualTo(first);
        await Assert.That(stored).IsEqualTo($"{first}:{second}:AQ==");
        stored = $"{second}:AQ==";
        var present = await store.ReadVersionedAsync(ImageKey, default);
        await Assert.That(present.Revision).IsEqualTo(second);
        await Assert.That(present.Image!.SequenceEqual(Payload)).IsTrue();
        await Assert.That((await store.ReadAsync(ImageKey, default))!.SequenceEqual(Payload)).IsTrue();
    }

    /// <summary>Only a refused revision becomes a conflict. A module without revisions is not used.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsConflictsAndOldModules()
    {
        var error = new IOException("Error: REACTIVEDB_CHECKPOINT_CONFLICT");
        var refusing = new IndexedDbCheckpointStore(static _ => Task.FromResult("AQ=="), (_, _) => Task.FromException(error));
        var conflict = await Assert.That(async () => await refusing.WriteVersionedAsync(ImageKey, Payload, string.Empty, default)).Throws<BrowserCheckpointConflictException>();
        await Assert.That(conflict!.InnerException).IsSameReferenceAs(error);
        await Assert.That(conflict.Message).Contains($"'{ImageKey}'");
        await Assert.That(async () => await refusing.ReadVersionedAsync(ImageKey, default)).Throws<InvalidOperationException>();
        var full = new IndexedDbCheckpointStore(static _ => Task.FromResult(":"), static (_, _) => Task.FromException(new IOException("QuotaExceededError")));
        await Assert.That(async () => await full.WriteVersionedAsync(ImageKey, Payload, string.Empty, default)).Throws<IOException>();
        await Assert.That(async () => await full.WriteVersionedAsync(ImageKey, Payload, null!, default)).Throws<ArgumentNullException>();
        await Assert.That(async () => await full.WriteVersionedAsync(" ", Payload, string.Empty, default)).Throws<ArgumentException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await full.WriteVersionedAsync(ImageKey, Payload, string.Empty, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation prevents work before calls and rejects reads canceled in flight.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationBoundaries()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var calls = 0;
        var store = new IndexedDbCheckpointStore(
            _ =>
            {
                calls++;
                return Task.FromResult(string.Empty);
            },
            (_, _) =>
            {
                calls++;
                return Task.CompletedTask;
            });
        await Assert.That(async () => await store.ReadAsync("test", canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await store.WriteAsync("test", Payload, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(0);
        using var inFlight = new CancellationTokenSource();
        var canceling = new IndexedDbCheckpointStore(
            async _ =>
            {
                await inFlight.CancelAsync();
                return string.Empty;
            },
            static (_, _) => Task.CompletedTask);
        await Assert.That(async () => await canceling.ReadAsync("test", inFlight.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Quota and read errors propagate; a completed write remains acknowledged after cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublicationErrorsAndAcknowledgment()
    {
        var error = new IOException("Quota exceeded.");
        var failing = new IndexedDbCheckpointStore(_ => Task.FromException<string>(error), (_, _) => Task.FromException(error));
        await Assert.That(async () => await failing.ReadAsync("test", default)).Throws<IOException>();
        await Assert.That(async () => await failing.WriteAsync("test", Payload, default)).Throws<IOException>();
        using var cancellation = new CancellationTokenSource();
        var published = false;
        var store = new IndexedDbCheckpointStore(static _ => Task.FromResult(string.Empty), async (_, _) =>
        {
            published = true;
            await cancellation.CancelAsync();
        });
        await store.WriteAsync("test", Payload, cancellation.Token);
        await Assert.That(published).IsTrue();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
    }
}
