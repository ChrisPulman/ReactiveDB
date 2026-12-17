// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Streaming JSON line checks.</summary>
public sealed class JsonLinesTests
{
    /// <summary>Long record length.</summary>
    private const int LongRecord = 9000;

    /// <summary>Two records.</summary>
    private const int Pair = 2;

    /// <summary>Record size bound.</summary>
    private const int RecordLimit = 1024;

    /// <summary>Record values.</summary>
    private static readonly int[] Records = [1, Pair];

    /// <summary>Indented metadata options.</summary>
    private static readonly System.Text.Json.JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };

    /// <summary>Grows across input blocks and honors limits without allocating the maximum.</summary>
    /// <param name="limit">Record byte limit.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(4096)]
    [Arguments(9000)]
    [Arguments(int.MaxValue)]
    public async Task BoundedGrowth(int limit)
    {
        var size = Math.Min(limit, LongRecord);
        var text = $"{new string(' ', size - 1)}1\n2";
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var values = await JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, limit, CancellationToken.None).ToArrayAsync();
        await Assert.That(values.Length).IsEqualTo(Pair);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(Pair);
    }

    /// <summary>Rejects malformed, blank and oversized records.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="limit">Record limit.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\n", 4)]
    [Arguments("x", 4)]
    [Arguments("12345", 4)]
    public async Task RejectsInvalid(string text, int limit)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        await Assert.That(async () => await JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, limit, CancellationToken.None).ToArrayAsync()).Throws<System.Text.Json.JsonException>();
    }

    /// <summary>Writes and round trips records.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WritesRecords()
    {
        await using var stream = new MemoryStream();
        await JsonLines.WriteAsync(stream, Records.ToAsyncEnumerable(), JsonLinesTestContext.Default.Int32, CancellationToken.None);
        await Assert.That(Encoding.UTF8.GetString(stream.ToArray())).IsEqualTo("1\n2\n");
    }

    /// <summary>Validates arguments and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ValidatesArguments()
    {
        await using var stream = new MemoryStream();
        var metadata = JsonLinesTestContext.Default.Int32;
        await Assert.That(async () => await JsonLines.ReadAsync(null!, metadata, RecordLimit, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await JsonLines.ReadAsync<int>(stream, null!, RecordLimit, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await JsonLines.ReadAsync(stream, metadata, 0, CancellationToken.None).ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await JsonLines.ReadAsync(stream, metadata, RecordLimit, cancellationToken: new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await JsonLines.WriteAsync(null!, AsyncEnumerable.Empty<int>(), metadata, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await JsonLines.WriteAsync(stream, null!, metadata, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await JsonLines.WriteAsync(stream, AsyncEnumerable.Empty<int>(), null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var indented = new JsonLinesTestContext(IndentedOptions);
        await Assert.That(async () => await JsonLines.WriteAsync(stream, AsyncEnumerable.Empty<int>(), indented.Int32, CancellationToken.None)).Throws<ArgumentException>();
        await JsonLines.WriteAsync(stream, AsyncEnumerable.Empty<int>(), metadata, CancellationToken.None);
        await Assert.That((await JsonLines.ReadAsync(stream, metadata, RecordLimit, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
    }

    /// <summary>Supports disposing immediately after the final unterminated record.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopsAfterFinalRecord()
    {
        await using var stream = new MemoryStream("1"u8.ToArray());
        await using var enumerator = JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsEqualTo(1);
    }

    /// <summary>Combines enumeration cancellation and stops after a terminated record.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumerationCancellation()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using var stream = new MemoryStream("1\n2\n"u8.ToArray());
        await using var enumerator = JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, first.Token).GetAsyncEnumerator(second.Token);
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await second.CancelAsync();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await JsonLines.WriteAsync(stream, Records.ToAsyncEnumerable(), JsonLinesTestContext.Default.Int32, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Stops reading a terminated record early and propagates source errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyStopAndSourceFailure()
    {
        await using var stream = new MemoryStream("1\n2\n"u8.ToArray());
        await using var enumerator = JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await enumerator.DisposeAsync();
        await using var output = new MemoryStream();
        await Assert.That(async () => await JsonLines.WriteAsync(output, Failure(), JsonLinesTestContext.Default.Int32, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Exercises asynchronously completing stream operations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DelayedStream()
    {
        await using var stream = new JsonLinesDelayedStream();
        await JsonLines.WriteAsync(stream, FailureFree(), JsonLinesTestContext.Default.Int32, CancellationToken.None);
        stream.Position = 0;
        var values = await JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None).ToArrayAsync();
        await Assert.That(values.Length).IsEqualTo(1);
    }

    /// <summary>Propagates stream failures and supports disposal before reading.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StreamFailure()
    {
        await using var stream = new JsonLinesDelayedStream();
        await using var unread = JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None).GetAsyncEnumerator();
        await unread.DisposeAsync();
        await stream.DisposeAsync();
        await Assert.That(async () => await JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None).ToArrayAsync()).Throws<ObjectDisposedException>();
        await Assert.That(async () => await JsonLines.WriteAsync(stream, FailureFree(), JsonLinesTestContext.Default.Int32, CancellationToken.None)).Throws<ObjectDisposedException>();
    }

    /// <summary>Completes with linked enumeration cancellation tokens.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LinkedCompletion()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using var stream = new MemoryStream("1\n"u8.ToArray());
        var values = await JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, first.Token).ToArrayAsync(second.Token);
        await Assert.That(values.Length).IsEqualTo(1);
    }

    /// <summary>Reads final unterminated values and CRLF.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsRecords()
    {
        await using var stream = new MemoryStream("1\r\n2"u8.ToArray());
        var values = new List<int>();
        await foreach (var value in JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, RecordLimit, CancellationToken.None))
        {
            values.Add(value);
        }

        await Assert.That(values.Count).IsEqualTo(Pair);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(Pair);
    }

    /// <summary>Produces asynchronously completing records.</summary>
    /// <returns>Records.</returns>
    private static async IAsyncEnumerable<int> FailureFree()
    {
        await Task.Yield();
        yield return 1;
    }

    /// <summary>Produces a source error after a record.</summary>
    /// <returns>A failing sequence.</returns>
    /// <exception cref="InvalidOperationException">The source fails deliberately.</exception>
    private static async IAsyncEnumerable<int> Failure()
    {
        await Task.Yield();
        yield return 1;
        throw new InvalidOperationException("Source failed.");
    }
}
