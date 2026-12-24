// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates excluded Avro values without retaining their decoded results.</summary>
public static partial class AvroFile
{
    /// <summary>Validates and skips one schema-directed datum.</summary>
    /// <param name="source">Decoded in-memory block.</param>
    /// <param name="schema">Schema describing the datum.</param>
    /// <param name="depth">Enclosing value depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">The datum or selected union branch is invalid.</exception>
    private static void SkipDatum(MemoryStream source, Node schema, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (schema.Branches is { } branches)
        {
            var branch = SkipUnionTag(source, branches.Length, token);
            SkipDatum(source, branches[branch], depth, token);
            return;
        }

        if (schema.NullIndex >= 0)
        {
            var branch = SkipUnionTag(source, NullableBranches, token);
            if (branch == schema.NullIndex)
            {
                return;
            }

            schema = schema.Element!;
        }

        if (schema.Conversion is { } conversion)
        {
            _ = conversion.Decode(source, token);
            return;
        }

        switch (schema.Kind)
        {
            case RecordKind:
            {
                SkipRecord(source, schema, Enter(depth), token);
                break;
            }

            case "array" or "map":
            {
                SkipCollection(source, schema, Enter(depth), token);
                break;
            }

            default:
            {
                SkipScalar(source, schema, token);
                break;
            }
        }
    }

    /// <summary>Reads and validates the index of a union branch.</summary>
    /// <param name="source">Decoded in-memory block.</param>
    /// <param name="count">Number of union branches.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The selected branch index.</returns>
    /// <exception cref="InvalidDataException">The branch is outside the union.</exception>
    private static int SkipUnionTag(MemoryStream source, int count, CancellationToken token)
    {
        var branch = Long(source, token);
        return branch < 0 || branch >= count
            ? throw new InvalidDataException("Invalid Avro union branch.")
            : (int)branch;
    }

    /// <summary>Validates and skips a record in schema field order.</summary>
    /// <param name="source">Decoded in-memory block.</param>
    /// <param name="schema">Record schema.</param>
    /// <param name="depth">Already-entered record depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">A field datum is invalid.</exception>
    private static void SkipRecord(MemoryStream source, Node schema, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var (_, type) in schema.Fields)
        {
            SkipDatum(source, type, depth, token);
        }
    }
}
