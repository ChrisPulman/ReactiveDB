// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Accounts for encoded column streams and the stripe footer together.</summary>
internal sealed class OrcWriteBudget
{
    /// <summary>Bytes available in the current stripe.</summary>
    private int _remaining = OrcFile.MaxStreamBytes;

    /// <summary>Gets the strict, BOM-free encoder shared by columns and schema validation.</summary>
    internal static UTF8Encoding Utf8 { get; } = new(false, true);

    /// <summary>Reserves space before appending the next payload.</summary>
    /// <param name="count">Payload size.</param>
    /// <exception cref="InvalidDataException">The encoded stripe is too large.</exception>
    internal void Consume(int count)
    {
        if (count > _remaining)
        {
            throw new InvalidDataException("ORC stripe exceeds 64 MiB. Reduce the stripe row count.");
        }

        _remaining -= count;
    }

    /// <summary>Starts the next stripe.</summary>
    internal void Reset() => _remaining = OrcFile.MaxStreamBytes;
}
