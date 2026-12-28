// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Compiles container-local Avro schemas.</summary>
public static partial class AvroFile
{
    /// <summary>Named record discriminator.</summary>
    private const string RecordKind = "record";

    /// <summary>Union discriminator.</summary>
    private const string UnionKind = "union";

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

        /// <summary>Gets the qualified name of a named type.</summary>
        internal string FullName { get; init; } = string.Empty;

        /// <summary>Gets the reader declaration for aliases and defaults.</summary>
        internal JsonElement Declaration { get; init; }

        /// <summary>Gets or sets a projection bound to this container.</summary>
        internal Func<Stream, int, CancellationToken, object?>? Resolve { get; set; }

        /// <summary>Gets or sets the ordered record layout.</summary>
        internal (string Name, Node Type)[] Fields { get; set; } = [];

        /// <summary>Gets the collection element or non-null branch.</summary>
        internal Node? Element { get; init; }

        /// <summary>Gets the ordered branches for a general union, absent for nullable pairs.</summary>
        internal Node[]? Branches { get; init; }

        /// <summary>Gets the null branch index, or minus one for non-unions.</summary>
        internal int NullIndex { get; init; } = -1;

        /// <summary>Gets or sets enum symbols in ordinal order.</summary>
        internal string[] Symbols { get; set; } = [];

        /// <summary>Gets or sets fixed byte length.</summary>
        internal int Size { get; set; }

        /// <summary>Gets or sets the decimal parameters used when matching two decimal schemas.</summary>
        internal (int Precision, int Scale)? DecimalShape { get; set; }

        /// <summary>Gets or sets the logical conversion for this definition.</summary>
        internal Logical? Conversion { get; set; }

        /// <summary>Gets or sets a value indicating whether a nanosecond count is an instant rather than a local clock.</summary>
        internal bool IsInstant { get; set; }

        /// <summary>Gets the primitive reader.</summary>
        internal Func<Stream, CancellationToken, object?>? Reader { get; init; }
    }

    /// <summary>Resolves references in definition order without expanding recursive records.</summary>
    /// <param name="logical">Whether logical annotations are enabled.</param>
    /// <param name="retain">Whether the reader retains its declaration metadata.</param>
    private sealed class Binder(bool logical, bool retain = false)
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
                ? Annotate(new(kind) { Reader = reader }, schema)
                : BindComplex(schema, scope, kind, simple);
        }

        /// <summary>Named definitions share node identity. All other branches are unique by physical kind.</summary>
        /// <param name="branch">Resolved branch.</param>
        /// <returns>Duplicate detection key.</returns>
        private static object BranchKey(Node branch) => branch.Kind is RecordKind or "enum" or "fixed" ? branch : branch.Kind;

        /// <summary>Preserves unwrapped nullable pairs without allocating a branch array or set.</summary>
        /// <param name="left">First alternative.</param>
        /// <param name="right">Second alternative.</param>
        /// <returns>Nullable or tagged union.</returns>
        /// <exception cref="InvalidDataException">Both alternatives identify the same type.</exception>
        private static Node Pair(Node left, Node right)
        {
            if (Equals(BranchKey(left), BranchKey(right)))
            {
                throw new InvalidDataException("Duplicate Avro union branch.");
            }

            if (left.Kind == "null")
            {
                return new(UnionKind) { Element = right, NullIndex = 0 };
            }

            return right.Kind == "null"
                ? new(UnionKind) { Element = left, NullIndex = 1 }
                : new(UnionKind) { Branches = [left, right] };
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

        /// <summary>Binds optional conversion and resolution metadata.</summary>
        /// <param name="node">Scalar schema node.</param>
        /// <param name="schema">Schema declaration.</param>
        /// <returns>The annotated node.</returns>
        private Node Annotate(Node node, JsonElement schema)
        {
            node.DecimalShape = DecimalShape(node, schema);
            node.Conversion = logical ? BindLogical(schema, node.Kind, node.Size) : null;
            node.IsInstant = node.Conversion is not null && schema.GetProperty("logicalType").ValueEquals("timestamp-nanos");
            return node;
        }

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
                if (kind is RecordKind or "enum" or "fixed")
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
            var node = new Node(kind) { FullName = name, Declaration = retain ? schema : default };
            if (!_names.TryAdd(name, node))
            {
                throw new InvalidDataException($"Duplicate Avro name '{name}'.");
            }

            if (kind == RecordKind)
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
                _ = Annotate(node, schema);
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

            var result = new (string, Node)[(int)Count(fields.GetArrayLength())];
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

        /// <summary>Compiles a union while preserving the compact nullable-pair representation.</summary>
        /// <param name="schema">Union branches.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <returns>Union node.</returns>
        /// <exception cref="InvalidDataException">The union is empty, nested, duplicated or exceeds bounds.</exception>
        private Node Union(JsonElement schema, string scope)
        {
            var length = (int)Count(schema.GetArrayLength());
            if (length == 0)
            {
                throw new InvalidDataException("Avro unions require a nonempty branch list.");
            }

            if (length == NullableBranches)
            {
                return Pair(Branch(schema[0], scope), Branch(schema[1], scope));
            }

            var branches = new Node[length];
            var seen = new HashSet<object>();
            var index = 0;
            foreach (var item in schema.EnumerateArray())
            {
                var branch = Branch(item, scope);
                if (!seen.Add(BranchKey(branch)))
                {
                    throw new InvalidDataException("Duplicate Avro union branch.");
                }

                branches[index] = branch;
                index++;
            }

            return new(UnionKind) { Branches = branches };
        }

        /// <summary>Resolves a single non-union alternative.</summary>
        /// <param name="item">One branch definition.</param>
        /// <param name="scope">Enclosing namespace.</param>
        /// <returns>Resolved alternative.</returns>
        /// <exception cref="InvalidDataException">A union is nested directly in a union.</exception>
        private Node Branch(JsonElement item, string scope) => item.ValueKind == JsonValueKind.Array
            ? throw new InvalidDataException("Avro union branches cannot be unions.")
            : Bind(item, scope);
    }
}
