// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries bounded caller-owned binary and UTF8 input.</summary>
public static class BlobReadQueryExtensions
{
    /// <summary>Quoted tokens and explicit source bindings.</summary>
    private static readonly Regex Source = new(
        "'(?:(?:'')|[^'])*'|\"(?:(?:\"\")|[^\"])*\"|\\bread_(?:blob|text)\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Caller-owned stream members.</summary>
    /// <param name="stream">Readable input, left open.</param>
    extension(Stream stream)
    {
        /// <summary>Queries read_blob('input') or read_text('input') with explicit metadata.</summary>
        /// <param name="sql">SQL SELECT.</param>
        /// <param name="filename">Caller supplied display filename.</param>
        /// <param name="lastModified">Caller supplied modification timestamp.</param>
        /// <param name="maxBytes">Maximum accepted input bytes.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>Projected rows.</returns>
        /// <exception cref="ArgumentException">Input is not readable.</exception>
        /// <exception cref="FormatException">Source binding is invalid.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryBlobReadAsync(string sql, string filename, DateTimeOffset? lastModified, int maxBytes, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentNullException.ThrowIfNull(filename);
            ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
            if (!stream.CanRead)
            {
                throw new ArgumentException("Input must be readable.", nameof(stream));
            }

            var text = false;
            var found = false;
            var bound = Source.Replace(sql, match =>
            {
                if (!match.Value.StartsWith("read_", StringComparison.OrdinalIgnoreCase))
                {
                    return match.Value;
                }

                if (found)
                {
                    throw new FormatException("Only one input binding is supported.");
                }

                found = true;
                text = match.Value.StartsWith("read_text", StringComparison.OrdinalIgnoreCase);
                return "input";
            });
            if (!found)
            {
                throw new FormatException("Expected read_blob('input') or read_text('input').");
            }

            var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in new[] { "content", "size", "filename", "last_modified" })
            {
                columns.Add(name, row => row[name]);
            }

            return Rows(stream, text, filename, lastModified, maxBytes, cancellationToken).QuerySql(bound, columns, cancellationToken);
        }
    }

    /// <summary>Reads the single bounded row.</summary>
    /// <param name="stream">Input stream.</param>
    /// <param name="text">Whether to decode UTF8.</param>
    /// <param name="filename">Display filename.</param>
    /// <param name="lastModified">Modification time.</param>
    /// <param name="maxBytes">Byte limit.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>One input row.</returns>
    /// <exception cref="InvalidDataException">Input exceeds limit.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(
        Stream stream,
        bool text,
        string filename,
        DateTimeOffset? lastModified,
        int maxBytes,
        [EnumeratorCancellation] CancellationToken token)
    {
        const int BufferSize = 8192;
        await using var output = new MemoryStream();
        var buffer = new byte[BufferSize];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(BufferSize, maxBytes - output.Length + 1)), token).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maxBytes)
            {
                throw new InvalidDataException("Input exceeds the byte limit.");
            }

            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
        }

        var bytes = output.ToArray();
        yield return new Dictionary<string, object?>
        {
            ["content"] = text ? new UTF8Encoding(false, true).GetString(bytes) : new Blob(bytes),
            ["size"] = (long)bytes.Length,
            ["filename"] = filename,
            ["last_modified"] = lastModified,
        };
    }
}
