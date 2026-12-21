// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Native sequence metadata over captured counter state.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Sequence metadata fields.</summary>
    private static readonly SqlMetadata SequencesMetadata = new(
        "database_name database_oid schema_name schema_oid sequence_name sequence_oid comment tags temporary start_value min_value max_value increment_by cycle last_value sql");

    /// <summary>Enumerates captured sequences without allocating values.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Sequence metadata ordered by stored name.</returns>
    private IEnumerable<object?[]> SequencesRows(CancellationToken token)
    {
        string[] names = [.. sequences.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        for (var identity = 0; identity < names.Length; identity++)
        {
            token.ThrowIfCancellationRequested();
            var name = names[identity];
            var sequence = sequences[name];
            var cycle = sequence.Cycle ? " CYCLE" : string.Empty;
            var sql = string.Create(
                CultureInfo.InvariantCulture,
                $"CREATE SEQUENCE {name} START WITH {sequence.Start} INCREMENT BY {sequence.Step} MINVALUE {sequence.Minimum} MAXVALUE {sequence.Maximum}{cycle}");
            yield return [Catalog, 0, Schema, 0, name, identity, null, null, false, sequence.Start, sequence.Minimum, sequence.Maximum, sequence.Step, sequence.Cycle, sequence.Current, sql];
        }
    }
}
