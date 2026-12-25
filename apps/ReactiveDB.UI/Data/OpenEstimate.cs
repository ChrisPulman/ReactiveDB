// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data;

/// <summary>The memory that a ReactiveDB database needs, estimated from its files before it is opened. A database is read into memory completely.</summary>
/// <param name="FileBytes">Size of the database file.</param>
/// <param name="LogBytes">Size of the change log.</param>
/// <param name="Segments">Number of files in the change log.</param>
/// <param name="AvailableBytes">Free memory of the computer, or zero when it is unknown.</param>
internal sealed record OpenEstimate(long FileBytes, long LogBytes, int Segments, long AvailableBytes)
{
    /// <summary>Part of the available memory that opening can use without a question.</summary>
    private const double SafeShare = 0.7;

    /// <summary>Gets the estimated memory while the database is open. It depends on the rows, of which some are read.</summary>
    internal long SteadyBytes { get; init; }

    /// <summary>Gets the estimated memory at the highest point of opening.</summary>
    internal long PeakBytes => (long)(SteadyBytes * MemoryDensity.Peak);

    /// <summary>Gets a value indicating whether opening could exhaust the memory, so that the user should decide.</summary>
    internal bool IsRisky => AvailableBytes > 0 && PeakBytes > AvailableBytes * SafeShare;

    /// <summary>Measures the files of a database.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>The estimate.</returns>
    internal static OpenEstimate For(string path)
    {
        var file = new FileInfo(path);
        var (bytes, segments) = DatabaseFiles.Measure(path);
        var memory = file.Exists ? file.Length * MemoryDensity.Measure(path) : 0;
        FileInfo? longest = null;
        foreach (var segment in DatabaseFiles.Segments(path).Values)
        {
            longest = segment.Length > (longest?.Length ?? 0) ? segment : longest;
        }

        memory += longest is null ? 0 : bytes * MemoryDensity.Measure(longest.FullName);
        return new(file.Exists ? file.Length : 0, bytes, segments, FreeMemory.Measure()) { SteadyBytes = (long)memory };
    }
}
