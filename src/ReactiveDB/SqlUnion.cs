// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Constructs and inspects tagged single-member unions.</summary>
internal static class SqlUnion
{
    /// <summary>Tag inspection function.</summary>
    private const string TagFunction = "UNION_TAG";

    /// <summary>Member extraction argument count.</summary>
    private const int ExtractArity = 2;

    /// <summary>Binds a named union constructor.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="names">Member names.</param>
    /// <param name="readers">Member expressions.</param>
    /// <returns>Union reader.</returns>
    /// <exception cref="FormatException">Invalid member count.</exception>
    internal static Func<T, object?> Pack<T>(List<string> names, List<Func<T, object?>> readers)
    {
        if (names.Count != 1)
        {
            throw new FormatException("UNION_VALUE requires exactly one named member.");
        }

        var label = names[0];
        var input = readers[0];
        var child = SqlTypeInspection.Declaration(input);
        var type = child is null ? null : $"UNION({label} {SqlOrigin.Resolve(child)})";
        return SqlCollatedReader<T>.Inherit(SqlDeclaredReader<T>.Bind(row => new Value(label, input(row)), type), SqlCollatedReader<T>.Of(input).Field());
    }

    /// <summary>Binds union inspection.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not (TagFunction or "UNION_EXTRACT"))
        {
            return null;
        }

        if (args.Count != (name == TagFunction ? 1 : ExtractArity))
        {
            throw new FormatException("Invalid union function argument count.");
        }

        var source = args[0];
        return name == TagFunction
            ? SqlDeclaredReader<T>.Bind(row => Tagged(source(row))?.Label, "VARCHAR")
            : Extract(source, args[1]);
    }

    /// <summary>Binds a literal member once or checks a computed name against the declared members at runtime.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Union reader.</param>
    /// <param name="key">Requested member name.</param>
    /// <returns>Payload reader with a declaration for statically known members.</returns>
    private static Func<T, object?> Extract<T>(Func<T, object?> source, Func<T, object?> key)
    {
        var type = SqlTypeInspection.Declaration(source);
        if (key.Target is SqlLiteralReader<T> { Value: string label } && type is not null && SqlSetStruct.IsUnion(type) && type.EndsWith(')'))
        {
            foreach (var (name, payload) in SqlSetStruct.Fields(type))
            {
                if (label.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    object? Read(T row) => Tagged(source(row)) is { } value && label.Equals(value.Label, StringComparison.OrdinalIgnoreCase) ? value.Member : null;
                    return SqlDeclaredReader<T>.Bind(Read, payload);
                }
            }
        }

        return row => Lookup(Tagged(source(row)), key(row));
    }

    /// <summary>Returns null for an inactive declared member, including an explicitly null source.</summary>
    /// <param name="value">Tagged value.</param>
    /// <param name="key">Requested member.</param>
    /// <returns>Selected payload.</returns>
    /// <exception cref="FormatException">The requested member is unknown.</exception>
    private static object? Lookup(Value? value, object? key)
    {
        if (value is null)
        {
            return null;
        }

        if (key is string label)
        {
            if (label.Equals(value.Label, StringComparison.OrdinalIgnoreCase))
            {
                return value.Member;
            }

            if (value.Members?.ContainsKey(label) == true)
            {
                return null;
            }
        }

        throw new FormatException("Unknown union member.");
    }

    /// <summary>Validates a union operand without unwrapping its active payload.</summary>
    /// <param name="source">Input cell.</param>
    /// <returns>Union or SQL null.</returns>
    /// <exception cref="FormatException">Expected a union.</exception>
    private static Value? Tagged(object? source) => source switch
    {
        null => null,
        Value union => union,
        _ => throw new FormatException("Expected a union value."),
    };

    /// <summary>Retains the active tag even for a null member.</summary>
    /// <param name="Label">Active tag.</param>
    /// <param name="Member">Member value.</param>
    internal sealed record Value(string Label, object? Member)
    {
        /// <summary>Gets the shared member index when a cell has been converted to a declared union.</summary>
        internal IReadOnlyDictionary<string, SqlColumn>? Members { get; init; }

        /// <inheritdoc/>
        public bool Equals(Value? other) => other is not null && SqlKeyComparer.Equal(this, other, 0);

        /// <inheritdoc/>
        public override int GetHashCode() => SqlKeyComparer.Hash(this, 0);
    }
}
