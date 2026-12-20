// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks complete JSON discovery and SQL sampling overrides.</summary>
public sealed class JsonAutoFullSampleTests
{
    /// <summary>Per-record byte limit.</summary>
    private const int Limit = 1024;

    /// <summary>Complete sampling sentinel.</summary>
    private const int FullSample = -1;

    /// <summary>Expected record count.</summary>
    private const int RowCount = 3;

    /// <summary>Last record index.</summary>
    private const int LastRow = 2;

    /// <summary>Late fractional value.</summary>
    private const decimal Fraction = 1.5M;

    /// <summary>Array records whose last row adds a field and widens a number.</summary>
    private const string ArrayInput = "[{\"n\":1},{\"n\":2},{\"n\":1.5,\"late\":true}]";

    /// <summary>Equivalent newline-delimited records.</summary>
    private const string LinesInput = "{\"n\":1}\n{\"n\":2}\n{\"n\":1.5,\"late\":true}\n";

    /// <summary>Full discovery includes trailing fields and replays every record exactly once.</summary>
    /// <param name="lines">Whether records use newline framing.</param>
    /// <param name="seekable">Whether the source supports seeking.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(true, false)]
    public async Task CompleteDiscovery(bool lines, bool seekable)
    {
        var bytes = Encoding.UTF8.GetBytes(lines ? LinesInput : ArrayInput);
        await using var stream = seekable ? new MemoryStream(bytes) : new ForwardStream(bytes);
        var reader = lines ? "read_ndjson_auto" : "read_json_auto";
        var rows = await stream.QueryJsonAutoAsync(FullSample, Limit, $"SELECT * FROM {reader}('input')", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["n"]).IsEqualTo(1M);
        await Assert.That(rows[0]["late"]).IsNull();
        await Assert.That(rows[LastRow]["n"]).IsEqualTo(Fraction);
        await Assert.That(rows[LastRow]["late"]).IsTrue();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Full discovery begins at the current position rather than the start of a seekable stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StartsAtCurrentPosition()
    {
        const string prefix = "ignored prefix";
        await using var stream = new MemoryStream("""ignored prefix[{"n":1},{"n":2},{"n":1.5,"late":true}]"""u8.ToArray());
        stream.Position = Encoding.UTF8.GetByteCount(prefix);
        var rows = await stream.QueryJsonAutoAsync(FullSample, Limit, "SELECT * FROM read_json_auto('input')", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[LastRow]["late"]).IsTrue();
    }

    /// <summary>SQL named sampling overrides the API sample bound in both directions.</summary>
    /// <param name="sample">Named SQL sample size.</param>
    /// <param name="apiSample">API default sample size.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(-1, 1)]
    [Arguments(2, -1)]
    public async Task NamedSamplingOverrides(int sample, int apiSample)
    {
        await using var stream = new MemoryStream("[{\"a\":1},{\"a\":2,\"b\":true},{\"a\":3,\"late\":true}]"u8.ToArray());
        var rows = await stream.QueryJsonAutoAsync(apiSample, Limit, $"SELECT * FROM read_json_auto('input', sample_size={sample})", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["b"]).IsNull();
        await Assert.That(rows[1]["b"]).IsTrue();
        await Assert.That(rows[LastRow].ContainsKey("late")).IsEqualTo(sample == FullSample);
    }

    /// <summary>Rejects invalid SQL sampling bounds before reading a record.</summary>
    /// <param name="size">Invalid SQL argument.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("-2")]
    [Arguments("2147483648")]
    public async Task RejectsInvalidSqlSize(string size)
    {
        await using var stream = new MemoryStream();
        await Assert.That(() => stream.QueryJsonAutoAsync(1, Limit, $"SELECT * FROM read_json_auto('input', sample_size={size})", default)).Throws<FormatException>();
    }

    /// <summary>Rejects unsupported API sampling bounds.</summary>
    /// <param name="sample">Invalid sample size.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-2)]
    public async Task InvalidSample(int sample)
    {
        await using var stream = new MemoryStream("[]"u8.ToArray());
        await Assert.That(() => stream.QueryJsonAutoAsync(sample, Limit, "SELECT * FROM read_json_auto('input')", default)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Cancellation interrupts complete discovery before output is produced.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Cancellation()
    {
        await using var stream = new ForwardStream("{}\n"u8.ToArray());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await stream.QueryJsonAutoAsync(FullSample, Limit, "SELECT * FROM read_ndjson_auto('input')", cancellation.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Exposes an in-memory fixture as a forward-only source.</summary>
    /// <param name="bytes">Fixture bytes.</param>
    private sealed class ForwardStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;
    }
}
