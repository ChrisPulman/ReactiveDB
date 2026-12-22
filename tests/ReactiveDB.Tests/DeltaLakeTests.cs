// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises Delta JSON replay and actual active Parquet reads.</summary>
public sealed class DeltaLakeTests
{
    /// <summary>Fixture column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Initial supported protocol and unpartitioned metadata.</summary>
    private const string Initial = "{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}\n"
        + "{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{}}}\n";

    /// <summary>Replays removes and reads only active physical data.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsActiveParquetFiles()
    {
        await using var parquet = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [ValueColumn] = 1 }];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [ValueColumn] = typeof(int) }, parquet, CancellationToken.None);
        var requests = new List<string>();
        var resources = new Dictionary<string, byte[]>
        {
            ["_delta_log/00000000000000000000.json"] = CreateLog("{\"add\":{\"path\":\"old.parquet\"}}"),
            ["_delta_log/00000000000000000001.json"] = "{\"remove\":{\"path\":\"old.parquet\"}}\n{\"add\":{\"path\":\"live.parquet\"}}"u8.ToArray(),
            ["live.parquet"] = parquet.ToArray(),
        };
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            requests.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(resources[path], false));
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(1, Resolve, CancellationToken.None);
        await Assert.That(snapshot.GetPartitionValues(snapshot.ActiveFiles[0]).Count).IsEqualTo(0);
        await Assert.That(snapshot.Version).IsEqualTo(1L);
        await Assert.That(snapshot.ActiveFiles[0]).IsEqualTo("live.parquet");
        var actual = await snapshot.ReadAsync(Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0][ValueColumn]).IsEqualTo(1);
        using var execution = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var linkedRowCount = 0;
        await foreach (var row in snapshot.ReadAsync(Resolve, execution.Token).WithCancellation(enumeration.Token))
        {
            await Assert.That(row[ValueColumn]).IsEqualTo(1);
            linkedRowCount++;
        }

        await Assert.That(linkedRowCount).IsEqualTo(actual.Length);
        await Assert.That(requests.Contains("old.parquet")).IsFalse();
    }

    /// <summary>Rejects features requiring data transformations instead of returning incorrect rows.</summary>
    /// <param name="action">Unsupported log action.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"add\":{\"path\":\"x.parquet\",\"deletionVector\":{}}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7}}")]
    [Arguments("{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[\"p\"]}}")]
    [Arguments("{\"unknown\":{}}")]
    [Arguments("{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{\"delta.feature\":\"true\"}}}")]
    [Arguments("{\"add\":{\"path\":\"x.parquet\",\"partitionValues\":{\"p\":\"v\"}}}")]
    public async Task RejectsUnsupportedFeatures(string action)
    {
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(CreateLog(action)));
        }
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a path escaping caller resource scope.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsEscapingPath()
    {
        var bytes = CreateLog("{\"add\":{\"path\":\"%2E%2E/secret\"}}");
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects incomplete initial state and malformed action wrappers.</summary>
    /// <param name="log">Invalid transaction log.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("{}")]
    [Arguments("[]")]
    [Arguments("{\"txn\":{},\"commitInfo\":{}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}")]
    public async Task RejectsInvalidInitialState(string log)
    {
        var bytes = Encoding.UTF8.GetBytes(log);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Deduplicates additions, ignores removal of absent files and sorts active paths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NormalizesActiveFileSet()
    {
        const string actions = "{\"add\":{\"path\":\"z.parquet\"}}\n{\"add\":{\"path\":\"a.parquet\"}}\n"
            + "{\"add\":{\"path\":\"z.parquet\"}}\n{\"remove\":{\"path\":\"absent.parquet\"}}";
        var bytes = CreateLog(actions);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);
        const int expectedFiles = 2;
        await Assert.That(snapshot.ActiveFiles.Count).IsEqualTo(expectedFiles);
        await Assert.That(snapshot.ActiveFiles[0]).IsEqualTo("a.parquet");
        await Assert.That(snapshot.ActiveFiles[^1]).IsEqualTo("z.parquet");
    }

    /// <summary>Observes cancellation before opening any resource.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsBeforeResolution()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        static ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Resolver should not run.");
        }
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects unsafe path forms and missing path values before reading data.</summary>
    /// <param name="action">Invalid file action.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"add\":{\"path\":null}}")]
    [Arguments("{\"add\":{\"path\":\"\"}}")]
    [Arguments("{\"add\":{\"path\":\"file:secret\"}}")]
    [Arguments("{\"add\":{\"path\":\"folder\\\\secret\"}}")]
    [Arguments("{\"add\":{\"path\":\"/secret\"}}")]
    [Arguments("{\"add\":{\"path\":\"folder/./secret\"}}")]
    [Arguments("{\"add\":{\"path\":\"folder//secret\"}}")]
    public async Task RejectsInvalidFileActions(string action)
    {
        var bytes = CreateLog(action);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }

        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Accepts inert actions, null deletion vectors and empty partition values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsInertAndOptionalActions()
    {
        const string actions = "{\"commitInfo\":{}}\n{\"txn\":{}}\n"
            + "{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{\"custom\":\"value\"}}}\n"
            + "{\"add\":{\"path\":\"safe.parquet\",\"deletionVector\":null,\"partitionValues\":{}}}";
        var bytes = CreateLog(actions);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);
        await Assert.That(snapshot.ActiveFiles[0]).IsEqualTo("safe.parquet");
    }

    /// <summary>Encodes one log with the shared protocol and metadata prefix.</summary>
    /// <param name="actions">Additional actions.</param>
    /// <returns>UTF-8 log bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] CreateLog(string actions) => Encoding.UTF8.GetBytes(Initial + actions);
}
