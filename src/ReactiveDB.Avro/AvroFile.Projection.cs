// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Projects fields directly from the writer stream.</summary>
public static partial class AvroFile
{
    /// <summary>Wraps a private decoded block so projection can validate spans without copying them.</summary>
    /// <param name="buffer">Decoded bytes owned by the reader.</param>
    /// <returns>An internal read-only stream over the entire block.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream ReadBlock(byte[] buffer) => new(buffer, 0, buffer.Length, false, true);

    /// <summary>Validates an unprojected UTF-8 field in place.</summary>
    /// <param name="block">Decoded block with an accessible buffer.</param>
    /// <param name="token">Read cancellation.</param>
    /// <exception cref="EndOfStreamException">The declared string extends beyond the block.</exception>
    private static void SkipString(MemoryStream block, CancellationToken token)
    {
        var size = ByteCount(Long(block, token));
        if (size > block.Length - block.Position)
        {
            throw new EndOfStreamException();
        }

        _ = Utf8.GetCharCount(block.GetBuffer().AsSpan((int)block.Position, size));
        block.Position += size;
    }

    /// <summary>Container-scoped record plans.</summary>
    private sealed partial class Resolver
    {
        /// <summary>Indexes reader fields and rejects ambiguous mappings.</summary>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>Field indexes by name and alias.</returns>
        private static Dictionary<string, int> FieldLookup(Node reader)
        {
            var lookup = new Dictionary<string, int>(reader.Fields.Length, StringComparer.Ordinal);
            var index = 0;
            foreach (var field in reader.Declaration.GetProperty("fields").EnumerateArray())
            {
                if (!lookup.TryAdd(reader.Fields[index].Name, index))
                {
                    throw Mismatch();
                }

                foreach (var alias in Aliases(field))
                {
                    if (!lookup.TryAdd(alias, index))
                    {
                        throw Mismatch();
                    }
                }

                index++;
            }

            return lookup;
        }

        /// <summary>Requires a default for every absent field, including nullable fields.</summary>
        /// <param name="reader">Requested reader schema.</param>
        /// <param name="assigned">Fields supplied by the writer.</param>
        /// <returns>Default declarations.</returns>
        /// <exception cref="InvalidDataException">A required field has no default.</exception>
        private static JsonElement[] Defaults(Node reader, bool[] assigned)
        {
            var defaults = new JsonElement[assigned.Length];
            var index = 0;
            foreach (var field in reader.Declaration.GetProperty("fields").EnumerateArray())
            {
                if (!assigned[index] && !field.TryGetProperty("default", out defaults[index]))
                {
                    throw new InvalidDataException("Missing Avro reader field default.");
                }

                index++;
            }

            return defaults;
        }

        /// <summary>Decodes in wire order while preserving validation of discarded fields.</summary>
        /// <param name="source">Encoded input stream.</param>
        /// <param name="depth">Current nesting depth.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <param name="defaults">Defaults by reader field position.</param>
        /// <param name="actions">Wire-ordered field mappings.</param>
        /// <param name="token">Read cancellation.</param>
        /// <returns>Resolved record.</returns>
        private static Dictionary<string, object?> Project(
            Stream source,
            int depth,
            Node reader,
            JsonElement[] defaults,
            (string Name, Node Type)[] actions,
            CancellationToken token)
        {
            ChargeAllocation(source, RecordAllocationBytes * (1L + reader.Fields.Length));
            var row = new Dictionary<string, object?>(reader.Fields.Length, StringComparer.Ordinal);
            for (var index = 0; index < defaults.Length; index++)
            {
                var (name, type) = reader.Fields[index];
                var value = defaults[index];
                row.Add(name, value.ValueKind == JsonValueKind.Undefined ? null : DefaultValue(type, value, depth, source));
            }

            foreach (var (name, type) in actions)
            {
                if (name.Length == 0 && type.Kind == "string")
                {
                    SkipString((MemoryStream)source, token);
                    continue;
                }

                var result = Value(source, type, depth, token);
                if (name.Length != 0)
                {
                    row[name] = result;
                }
            }

            return row;
        }

        /// <summary>Reuses the ordinary record decoder when no fields need inserting, discarding or moving.</summary>
        /// <param name="reader">Requested field layout.</param>
        /// <param name="actions">Resolved fields in wire order, using the empty name for discarded fields.</param>
        /// <returns>Whether each action directly produces the next reader field.</returns>
        private static bool InReaderOrder(Node reader, (string Name, Node Type)[] actions)
        {
            if (actions.Length != reader.Fields.Length)
            {
                return false;
            }

            for (var i = 0; i < actions.Length; i++)
            {
                if (actions[i].Name != reader.Fields[i].Name)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Compiles a record in wire order with a reader-ordered result.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <param name="depth">Current nesting depth.</param>
        /// <returns>Record decoder.</returns>
        private Node BindRecord(Node writer, Node reader, int depth)
        {
            if (_records.TryGetValue((writer, reader), out var cached))
            {
                return cached;
            }

            if (!Named(writer, reader))
            {
                throw Mismatch();
            }

            var plan = new Node(RecordKind);
            _records.Add((writer, reader), plan);
            var fields = FieldLookup(reader);
            var actions = new (string Name, Node Type)[writer.Fields.Length];
            var assigned = new bool[reader.Fields.Length];
            for (var i = 0; i < actions.Length; i++)
            {
                var (name, type) = writer.Fields[i];
                if (fields.TryGetValue(name, out var index))
                {
                    if (assigned[index])
                    {
                        throw Mismatch();
                    }

                    assigned[index] = true;
                    var target = reader.Fields[index];
                    actions[i] = (target.Name, Bind(type, target.Type, Enter(depth)));
                }
                else
                {
                    actions[i] = (string.Empty, type);
                }
            }

            if (InReaderOrder(reader, actions))
            {
                plan.Fields = actions;
                return plan;
            }

            var defaults = Defaults(reader, assigned);
            plan.Resolve = (source, level, token) => Project(source, Enter(level), reader, defaults, actions, token);
            return plan;
        }
    }
}
