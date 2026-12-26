// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded external diagnostic storage and explicit flushing.</summary>
[NotInParallel]
public sealed class SqlLogSinkTests
{
    /// <summary>First test event.</summary>
    private const string First = "first";

    /// <summary>UTF-8 test event.</summary>
    private const string UnicodeEvent = "\u00e9vent";

    /// <summary>Checks standard error output, flush selection and failure propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StandardError()
    {
        await using var writer = new FlushWriter();
        SqlLogSink.WriteStandardError(writer, First, false);
        await Assert.That(writer.Flushes).IsEqualTo(0);
        SqlLogSink.WriteStandardError(writer, "second", true);
        await Assert.That(writer.Flushes).IsEqualTo(1);
        await Assert.That(writer.ToString()).IsEqualTo($"{First}{Environment.NewLine}second{Environment.NewLine}");
        await using var failure = new FailingWriter();
        await Assert.That(() => SqlLogSink.WriteStandardError(failure, "third", false)).Throws<IOException>();
        SqlLogSink.Write("stderr", string.Empty, "sink test", false);
    }

    /// <summary>Checks file append, durable flush, UTF-8 and sink errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FileAppendAndErrors()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            SqlLogSink.Write("file", directory, First, false);
            SqlLogSink.Write("file", directory, UnicodeEvent, true);
            var path = Path.Combine(directory, SqlLogSink.FileName);
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo($"{First}{Environment.NewLine}{UnicodeEvent}{Environment.NewLine}");
            await Assert.That(() => SqlLogSink.Write("missing", directory, "event", false)).Throws<ArgumentException>();
            await Assert.That(() => SqlLogSink.Write("file", path, "event", false)).Throws<IOException>();
            await Assert.That(() => SqlLogSink.Write("file", directory, new('\u00e9', SqlLogSink.MaximumFileBytes), false)).Throws<ArgumentException>();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo($"{First}{Environment.NewLine}{UnicodeEvent}{Environment.NewLine}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks exact boundaries, all archive generations and bounded retention.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RotationAndRetention()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(directory, SqlLogSink.FileName);
            const int generations = 6;
            const int flushInterval = 2;
            const int retainedFiles = 4;
            for (var generation = 0; generation < generations; generation++)
            {
                var line = new string((char)('a' + generation), SqlLogSink.MaximumFileBytes - Environment.NewLine.Length);
                SqlLogSink.Write("file", directory, line, generation % flushInterval == 0);
                await Assert.That(new FileInfo(path).Length).IsEqualTo((long)SqlLogSink.MaximumFileBytes);
            }

            await Assert.That(Directory.GetFiles(directory).Length).IsEqualTo(retainedFiles);
            await Assert.That((await File.ReadAllTextAsync(path))[0]).IsEqualTo('f');
            await Assert.That((await File.ReadAllTextAsync($"{path}.1"))[0]).IsEqualTo('e');
            await Assert.That((await File.ReadAllTextAsync($"{path}.2"))[0]).IsEqualTo('d');
            await Assert.That((await File.ReadAllTextAsync($"{path}.3"))[0]).IsEqualTo('c');
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Models a failing standard error destination.</summary>
    private sealed class FailingWriter : StringWriter
    {
        /// <inheritdoc/>
        /// <exception cref="IOException">Always fails.</exception>
        public override void WriteLine(string? value) => throw new IOException("Sink failure.");
    }

    /// <summary>Records explicit flush calls from the standard error sink.</summary>
    private sealed class FlushWriter : StringWriter
    {
        /// <summary>Gets the explicit flush count.</summary>
        internal int Flushes { get; private set; }

        /// <inheritdoc/>
        public override void Flush() => Flushes++;
    }
}
