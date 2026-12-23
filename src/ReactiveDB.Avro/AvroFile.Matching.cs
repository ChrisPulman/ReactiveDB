// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Matches physical schemas and reader aliases.</summary>
public static partial class AvroFile
{
    /// <summary>Schema matching for reader branches.</summary>
    private sealed partial class Resolver
    {
        /// <summary>Requires equal precision and scale when both types are decimals.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>Whether the two annotations permit resolution.</returns>
        private static bool CompatibleDecimals(Node writer, Node reader) =>
            writer.DecimalShape is not { } left || reader.DecimalShape is not { } right || left.Equals(right);

        /// <summary>Determines structural compatibility without consuming any writer data.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>Whether the nodes can match.</returns>
        private static bool Matches(Node writer, Node reader)
        {
            if (writer.Kind == UnionKind || reader.Kind == UnionKind)
            {
                return true;
            }

            return writer.Kind != reader.Kind ? Promotion(writer, reader) is not null : CompatibleDecimals(writer, reader) && reader.Kind switch
            {
                "array" or "map" => Matches(writer.Element!, reader.Element!),
                RecordKind or "enum" => Named(writer, reader),
                "fixed" => writer.Size == reader.Size && Named(writer, reader),
                _ => true,
            };
        }

        /// <summary>Compares short names or a reader alias qualified in the reader namespace.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>Whether the names match.</returns>
        private static bool Named(Node writer, Node reader)
        {
            var last = reader.FullName.LastIndexOf('.');
            if (writer.FullName.AsSpan(writer.FullName.LastIndexOf('.') + 1).SequenceEqual(reader.FullName.AsSpan(last + 1)))
            {
                return true;
            }

            var scope = last < 0 ? string.Empty : reader.FullName[..last];
            foreach (var alias in Aliases(reader.Declaration))
            {
                if (ReferenceName(alias, scope) == writer.FullName)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Reads optional reader aliases.</summary>
        /// <param name="declaration">Reader declaration.</param>
        /// <returns>Aliases in declared order.</returns>
        private static IEnumerable<string> Aliases(JsonElement declaration)
        {
            if (declaration.TryGetProperty("aliases", out var aliases))
            {
                if (aliases.ValueKind != JsonValueKind.Array)
                {
                    throw Mismatch();
                }

                foreach (var alias in aliases.EnumerateArray())
                {
                    yield return alias.ValueKind == JsonValueKind.String ? alias.GetString()! : throw Mismatch();
                }
            }
        }

        /// <summary>Maps writer symbols to reader symbols or the reader enum default.</summary>
        /// <param name="writer">Physical writer schema.</param>
        /// <param name="reader">Requested reader schema.</param>
        /// <returns>An ordinal decoder.</returns>
        private static Node BindEnum(Node writer, Node reader)
        {
            if (!Named(writer, reader))
            {
                throw Mismatch();
            }

            var fallback = reader.Declaration.TryGetProperty("default", out var value) ? (string?)ScalarDefault(reader, value) : null;
            var symbols = new HashSet<string>(reader.Symbols, StringComparer.Ordinal);
            var mapped = new string[writer.Symbols.Length];
            for (var i = 0; i < mapped.Length; i++)
            {
                var symbol = writer.Symbols[i];
                mapped[i] = symbols.Contains(symbol) ? symbol : fallback!;
            }

            return new("mapped") { Reader = (source, token) => EnumSymbol(source, mapped, token) ?? throw Mismatch() };
        }
    }
}
