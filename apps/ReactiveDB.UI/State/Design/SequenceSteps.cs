// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Reads and changes sequences.</summary>
internal static class SequenceSteps
{
    /// <summary>Reads the settings of a sequence. Limits that every sequence has are left out.</summary>
    /// <param name="details">Stored sequence.</param>
    /// <returns>The settings.</returns>
    internal static SequenceModel Read(SequenceDetails details)
    {
        var rises = details.Increment > 0;
        var isLowest = details.Minimum == 1 ? rises : details.Minimum <= long.MinValue + 1;
        var isHighest = details.Maximum == -1 ? !rises : details.Maximum >= long.MaxValue - 1;
        return new(
            Clamp(details.Start),
            Clamp(details.Increment),
            isLowest ? null : Clamp(details.Minimum),
            isHighest ? null : Clamp(details.Maximum),
            details.Cycles);
    }

    /// <summary>Gets the value that the next row gets.</summary>
    /// <param name="details">Stored sequence.</param>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long Next(SequenceDetails details) => Clamp(details.Current is { } current ? current + details.Increment : details.Start);

    /// <summary>Writes the steps that change a sequence.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="details">Stored sequence.</param>
    /// <param name="item">New name.</param>
    /// <param name="requested">New settings.</param>
    /// <param name="next">Value that the next row gets.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Change(ISqlDialect dialect, SequenceDetails details, CatalogItem item, SequenceModel requested, long next)
    {
        var stored = new SchemaObject(details.Item) { Sequence = Read(details) };
        if (dialect == SqlDialects.Native)
        {
            // ReactiveDB creates a changed sequence again, so the new one has to continue where the old one stopped.
            stored = stored with { Sequence = stored.Sequence with { Start = Next(details) } };
            return dialect.Alter(stored, new(item) { Sequence = requested with { Start = next } });
        }

        var steps = dialect.Alter(stored, new(item) { Sequence = requested });
        if (next == Next(details))
        {
            return steps;
        }

        var sql = string.Create(CultureInfo.InvariantCulture, $"ALTER SEQUENCE {dialect.Relation(item)} RESTART WITH {next}");
        return [.. steps, new(sql, $"Continue sequence {item.Name} at {next:N0}")];
    }

    /// <summary>Converts a number to the range that statements accept.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The nearest number.</returns>
    private static long Clamp(Int128 value) => (long)Int128.Clamp(value, long.MinValue, long.MaxValue);
}
