// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams complete JSON values as a single declared SQL column.</summary>
internal static class SqlFileObjects
{
    /// <summary>Maximum UTF-8 bytes retained for each JSON value or line.</summary>
    private const int MaximumObjectBytes = 1024 * 1024;

    /// <summary>Creates a JSON object source without sampling or owning the stream.</summary>
    /// <param name="stream">Caller-owned readable stream.</param>
    /// <param name="lines">Whether each line is a separate JSON value.</param>
    /// <param name="token">Read and enumeration cancellation.</param>
    /// <returns>A single-column JSON source with lazy rows.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    internal static SqlFileData Read(Stream stream, bool lines, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new(["json"], ["JSON"], Rows(stream, lines, token));
    }

    /// <summary>Streams validated raw JSON text in the declared column.</summary>
    /// <param name="stream">Caller-owned input.</param>
    /// <param name="lines">Whether records use newline framing.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>One row per complete JSON value.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(Stream stream, bool lines, [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var value in new JsonObjectStream(MaximumObjectBytes, lines).Read(stream, token).ConfigureAwait(false))
        {
            yield return [value];
        }
    }
}
