// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE in the project root.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises Delta JSON replay and actual active Parquet reads.</summary>
public sealed class DeltaLakeTests
{
    /// <summary>Initial supported protocol and unpartitioned metadata.</summary>
    private const string Initial = "{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}\n{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{}}}\n";

    /// <summary>Replays removes and reads only active physical data.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsActiveParquetFiles()
    {
        await using var parquet = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["value"] = 1 }];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { ["value"] = typeof(int) }, parquet, CancellationToken.None);
        var requests = new List<string>();
        var resources = new Dictionary<string, byte[]>
        {
            ["_delta_log/00000000000000000000.json"] = Encoding.UTF8.GetBytes(Initial + "{\"add\":{\"path\":\"old.parquet\"}}"),
            ["_delta_log/00000000000000000001.json"] = Encoding.UTF8.GetBytes("{\"remove\":{\"path\":\"old.parquet\"}}\n{\"add\":{\"path\":\"live.parquet\"}}"),
            ["live.parquet"] = parquet.ToArray(),
        };
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            requests.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(resources[path], false));
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(1, Resolve);
        await Assert.That(snapshot.Version).IsEqualTo(1L);
        await Assert.That(snapshot.ActiveFiles.SequenceEqual(new[] { "live.parquet" })).IsTrue();
        var actual = await snapshot.ReadAsync(Resolve).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0]["value"]).IsEqualTo(1);
        await Assert.That(requests.Contains("old.parquet")).IsFalse();
    }

    /// <summary>Rejects features requiring data transformations instead of returning incorrect rows.</summary>
    /// <param name="action">Unsupported log action.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"add\":{\"path\":\"x.parquet\",\"deletionVector\":{}}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7}}")]
    [Arguments("{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[\"p\"]}}")]
    public async Task RejectsUnsupportedFeatures(string action)
    {
        ValueTask<Stream> Resolve(string path, CancellationToken token) => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(Initial + action)));
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a path escaping caller resource scope.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsEscapingPath()
    {
        ValueTask<Stream> Resolve(string path, CancellationToken token) => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(Initial + "{\"add\":{\"path\":\"%2E%2E/secret\"}}")));
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve)).Throws<FormatException>();
    }

    /// <summary>Observes cancellation before opening any resource.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsBeforeResolution()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        ValueTask<Stream> Resolve(string path, CancellationToken token) => throw new InvalidOperationException("Resolver should not run.");
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, cancellation.Token)).Throws<OperationCanceledException>();
    }
}
