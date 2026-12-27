// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Writes already redacted log events to host-selected sinks.</summary>
internal static class SqlLogSink
{
    /// <summary>Maximum UTF-8 bytes in each retained file.</summary>
    internal const int MaximumFileBytes = 1_048_576;

    /// <summary>Active file name; three numbered archives retain older events.</summary>
    internal const string FileName = "reactive.log";

    /// <summary>Serializes append and rotation across database handles.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Writes one line, optionally requesting a durable file flush.</summary>
    /// <param name="storage">Validated storage name.</param>
    /// <param name="directory">Trusted host-selected file directory.</param>
    /// <param name="line">Already redacted event text.</param>
    /// <param name="flush">Whether to explicitly flush the selected sink.</param>
    /// <exception cref="ArgumentException">The sink name is unknown or the event exceeds the file size limit.</exception>
    internal static void Write(string storage, string directory, string line, bool flush)
    {
        lock (Gate)
        {
            if (storage == "stderr")
            {
                WriteStandardError(Console.Error, line, flush);
                return;
            }

            if (storage != "file")
            {
                throw new ArgumentException("Unknown logging sink.", nameof(storage));
            }

            var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
            if (bytes.Length > MaximumFileBytes)
            {
                throw new ArgumentException("Log event exceeds the file size limit.", nameof(line));
            }

            _ = Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, FileName);
            if (File.Exists(path) && new FileInfo(path).Length + bytes.Length > MaximumFileBytes)
            {
                Rotate(path);
            }

            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(bytes);
            stream.Flush(flush);
        }
    }

    /// <summary>Writes through the selected standard error writer.</summary>
    /// <param name="writer">Standard error destination.</param>
    /// <param name="line">Redacted event text.</param>
    /// <param name="flush">Whether to explicitly flush the writer.</param>
    internal static void WriteStandardError(TextWriter writer, string line, bool flush)
    {
        writer.WriteLine(line);
        if (flush)
        {
            writer.Flush();
        }
    }

    /// <summary>Discards the oldest archive and shifts the remaining generations.</summary>
    /// <param name="path">Active log path.</param>
    private static void Rotate(string path)
    {
        File.Delete($"{path}.3");
        for (var generation = 2; generation >= 0; generation--)
        {
            var source = generation == 0 ? path : $"{path}.{generation}";
            if (File.Exists(source))
            {
                FileReplacement.Move(source, $"{path}.{generation + 1}", overwrite: true, CancellationToken.None);
            }
        }
    }
}
