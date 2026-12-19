// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Stores changed sequence entries with a null discriminator distinct from table names.</summary>
internal static class SqlSequenceStorage
{
    /// <summary>Writes new, advanced and deleted counters.</summary>
    /// <param name="writer">Journal or checkpoint writer.</param>
    /// <param name="before">Base catalog.</param>
    /// <param name="after">Committed catalog.</param>
    internal static void Write(Utf8JsonWriter writer, ImmutableDictionary<string, SqlSequence> before, ImmutableDictionary<string, SqlSequence> after)
    {
        if (ReferenceEquals(before, after))
        {
            return;
        }

        foreach (var pair in before)
        {
            if (after.ContainsKey(pair.Key))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteNullValue();
            writer.WriteStringValue(pair.Key);
            writer.WriteEndArray();
        }

        foreach (var (name, sequence) in after)
        {
            if (before.TryGetValue(name, out var original) && original == sequence)
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteNullValue();
            writer.WriteStringValue(name);
            writer.WriteNumberValue(sequence.Start);
            writer.WriteNumberValue(sequence.Step);
            writer.WriteNumberValue(sequence.Minimum);
            writer.WriteNumberValue(sequence.Maximum);
            writer.WriteBooleanValue(sequence.Cycle);
            if (sequence.Current is long value)
            {
                writer.WriteNumberValue(value);
            }

            writer.WriteEndArray();
        }
    }

    /// <summary>Replays a sequence entry.</summary>
    /// <param name="entry">Stored delta.</param>
    /// <param name="catalog">Previous sequence state.</param>
    /// <returns>Updated catalog.</returns>
    internal static ImmutableDictionary<string, SqlSequence> Read(JsonElement entry, ImmutableDictionary<string, SqlSequence> catalog)
    {
        const int start = 2;
        const int step = 3;
        const int minimum = 4;
        const int maximum = 5;
        const int cycle = 6;
        const int current = 7;
        var name = RecoveryContent.Text(entry[1]);
        return entry.GetArrayLength() == start
            ? catalog.Remove(name)
            : catalog.SetItem(name, new(
                entry[start].GetInt64(),
                entry[step].GetInt64(),
                entry[minimum].GetInt64(),
                entry[maximum].GetInt64(),
                entry[cycle].GetBoolean(),
                entry.GetArrayLength() > current ? entry[current].GetInt64() : null));
    }
}
