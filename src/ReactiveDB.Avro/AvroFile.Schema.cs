// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Compiles container-local Avro schemas.</summary>
public static partial class AvroFile
{
    /// <summary>Checks the depth of a record, map or array before descending.</summary>
    /// <param name="depth">Enclosing value depth.</param>
    /// <returns>Depth of this value.</returns>
    /// <exception cref="InvalidDataException">The value is too deeply nested.</exception>
    private static int Enter(int depth) => depth < MaximumDepth ? depth + 1 : throw new InvalidDataException("Avro value nesting exceeds the limit.");

    /// <summary>One bound schema, shared by its references for the duration of a container.</summary>
    /// <param name="kind">Wire type.</param>
    private sealed class Node(string kind)
    {
        /// <summary>Gets the physical type.</summary>
        internal string Kind { get; } = kind;

        /// <summary>Gets or sets the ordered record layout.</summary>
        internal (string Name, Node Type)[] Fields { get; set; } = [];

        /// <summary>Gets the collection element or non-null branch.</summary>
        internal Node? Element { get; init; }

        /// <summary>Gets the null branch index, or minus one for non-unions.</summary>
        internal int NullIndex { get; init; } = -1;

        /// <summary>Gets or sets enum symbols in ordinal order.</summary>
        internal string[] Symbols { get; set; } = [];

        /// <summary>Gets or sets fixed byte length.</summary>
        internal int Size { get; set; }

        /// <summary>Gets or sets the logical conversion for this definition.</summary>
        internal Logical? Conversion { get; set; }

        /// <summary>Gets the primitive reader.</summary>
        internal Func<Stream, CancellationToken, object?>? Reader { get; init; }
    }

    /// <summary>Resolves references in definition order without expanding recursive records.</summary>
    /// <param name="logical">Whether logical annotations are enabled.</param>
    private sealed class Binder(bool logical)
    {
        /// <summary>Definitions encountered in this container.</summary>
        private readonly Dictionary<string, Node> _names = [];

        /// <summary>Compiles one type or resolves a reference.</summary>
        /// <param name="schema">Writer schema.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <returns>Resolved schema.</returns>
        /// <exception cref="InvalidDataException">The schema or reference is invalid.</exception>
        internal Node Bind(JsonElement schema, string scope)
        {
            if (schema.ValueKind == JsonValueKind.Array)
            {
                return Union(schema, scope);
            }

            var simple = schema.ValueKind == JsonValueKind.String;
            var kind = simple ? schema.GetString()! : Text(schema, "type");
            return Decoders.TryGetValue(kind, out var reader)
                ? new(kind) { Reader = reader, Conversion = logical ? BindLogical(schema, kind, 0) : null }
                : BindComplex(schema, scope, kind, simple);
        }

        /// <summary>Requires an object member.</summary>
        /// <param name="owner">Containing object.</param>
        /// <param name="name">Property name.</param>
        /// <returns>JSON value.</returns>
        /// <exception cref="InvalidDataException">The member is absent.</exception>
        private static JsonElement Property(JsonElement owner, string name) =>
            owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out var value)
                ? value
                : throw new InvalidDataException($"Missing Avro property '{name}'.");

        /// <summary>Requires a string member.</summary>
        /// <param name="owner">Containing object.</param>
        /// <param name="name">Property name.</param>
        /// <returns>Member text.</returns>
        /// <exception cref="InvalidDataException">The member is not a string.</exception>
        private static string Text(JsonElement owner, string name) =>
            Property(owner, name) is { ValueKind: JsonValueKind.String } text
                ? text.GetString()!
                : throw new InvalidDataException($"Invalid Avro string property '{name}'.");

        /// <summary>Resolves named and collection schemas.</summary>
        /// <param name="schema">JSON declaration or reference.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <param name="kind">Type name.</param>
        /// <param name="simple">Whether this is a string reference.</param>
        /// <returns>Bound node.</returns>
        /// <exception cref="InvalidDataException">A name is unresolved.</exception>
        private Node BindComplex(JsonElement schema, string scope, string kind, bool simple)
        {
            if (!simple)
            {
                if (kind is "record" or "enum" or "fixed")
                {
                    return Define(schema, kind, scope);
                }

                if (kind is "array" or "map")
                {
                    var element = Property(schema, kind == "array" ? "items" : "values");
                    return new(kind) { Element = Bind(element, scope) };
                }
            }

            return _names.TryGetValue(ReferenceName(kind, scope), out var target)
                ? target
                : throw new InvalidDataException($"Unresolved Avro name '{kind}'.");
        }

        /// <summary>Registers a definition before binding any children.</summary>
        /// <param name="schema">Named declaration.</param>
        /// <param name="kind">Wire type.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <returns>Definition node.</returns>
        /// <exception cref="InvalidDataException">The name has already been defined.</exception>
        private Node Define(JsonElement schema, string kind, string scope)
        {
            var (name, current) = DefinitionName(schema, scope);
            var node = new Node(kind);
            if (!_names.TryAdd(name, node))
            {
                throw new InvalidDataException($"Duplicate Avro name '{name}'.");
            }

            if (kind == "record")
            {
                node.Fields = Fields(Property(schema, "fields"), current);
            }
            else if (kind == "enum")
            {
                node.Symbols = ValidateEnum(schema);
            }
            else
            {
                node.Size = ValidateFixed(schema);
                if (logical)
                {
                    node.Conversion = BindLogical(schema, kind, node.Size);
                }
            }

            return node;
        }

        /// <summary>Compiles ordered fields once per declaration.</summary>
        /// <param name="fields">Field list.</param>
        /// <param name="scope">Record namespace.</param>
        /// <returns>Field names and resolved types.</returns>
        /// <exception cref="InvalidDataException">A field is invalid or duplicated.</exception>
        private (string Name, Node Type)[] Fields(JsonElement fields, string scope)
        {
            if (fields.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("Avro fields must be an array.");
            }

            var result = new (string, Node)[fields.GetArrayLength()];
            var names = new HashSet<string>(StringComparer.Ordinal);
            var index = 0;
            foreach (var field in fields.EnumerateArray())
            {
                var name = Text(field, "name");
                ValidateSymbol(name);
                if (!names.Add(name))
                {
                    throw new InvalidDataException("Duplicate Avro record field.");
                }

                result[index] = (name, Bind(Property(field, "type"), scope));
                index++;
            }

            return result;
        }

        /// <summary>Compiles a nullable union without adding a value nesting level.</summary>
        /// <param name="schema">Union branches.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <returns>Union node.</returns>
        /// <exception cref="InvalidDataException">The union is unsupported.</exception>
        private Node Union(JsonElement schema, string scope)
        {
            if (schema.GetArrayLength() != NullableBranches || schema[0].ValueKind == JsonValueKind.Array || schema[1].ValueKind == JsonValueKind.Array)
            {
                throw new InvalidDataException("Expected two non-union Avro branches.");
            }

            var left = Bind(schema[0], scope);
            var right = Bind(schema[1], scope);
            if ((left.Kind == "null") == (right.Kind == "null"))
            {
                throw new InvalidDataException("Expected a nullable Avro union.");
            }

            return left.Kind == "null" ? new("union") { Element = right, NullIndex = 0 } : new("union") { Element = left, NullIndex = 1 };
        }
    }
}
