// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>The memory that a table would need.</summary>
/// <param name="Rows">Number of rows.</param>
/// <param name="Bytes">Estimated memory.</param>
/// <param name="Available">Free memory of the computer, or zero when it is unknown.</param>
internal sealed record HubSize(long Rows, long Bytes, long Available)
{
    /// <summary>Rows that are measured.</summary>
    private const int SampleRows = 500;

    /// <summary>Memory of a row beside its values.</summary>
    private const int RowBytes = 80;

    /// <summary>Memory of a value beside its text.</summary>
    private const int ValueBytes = 32;

    /// <summary>Part of the available memory that a table can use without a warning.</summary>
    private const double SafeShare = 0.5;

    /// <summary>Gets a value indicating whether the table could exhaust the memory.</summary>
    internal bool IsRisky => Available > 0 && Bytes > Available * SafeShare;

    /// <summary>Counts the rows of a table and measures some of them.</summary>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The estimate.</returns>
    internal static async Task<HubSize> MeasureAsync(HubTable table, CancellationToken cancellationToken)
    {
        var query = new TableQuery(table.Origin, [], []);
        var reader = table.Source.OpenReader();
        await using var owned = reader.ConfigureAwait(false);
        var rows = await reader.CountAsync(query, cancellationToken).ConfigureAwait(false);
        var sample = await reader.ReadAsync(query, 0, SampleRows, cancellationToken).ConfigureAwait(false);
        long bytes = 0;
        foreach (var row in sample)
        {
            bytes += RowBytes;
            foreach (var value in row)
            {
                bytes += ValueBytes + (value switch
                {
                    string text => text.Length * sizeof(char),
                    byte[] binary => binary.Length,
                    _ => 0L,
                });
            }
        }

        return new(rows, sample.Length == 0 ? 0 : bytes / sample.Length * rows, FreeMemory.Measure());
    }
}
