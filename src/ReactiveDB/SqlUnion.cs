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

        return row => new Value(names[0], readers[0](row));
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

        return row => Read(args[0](row), name == TagFunction, name == TagFunction ? null : args[1](row));
    }

    /// <summary>Reads a union tag or member.</summary>
    /// <param name="source">Union.</param>
    /// <param name="tag">Whether to return the tag.</param>
    /// <param name="key">Member name.</param>
    /// <returns>Tag or member value.</returns>
    /// <exception cref="FormatException">Invalid source or member.</exception>
    private static object? Read(object? source, bool tag, object? key)
    {
        if (source is null)
        {
            return null;
        }

        if (source is not Value union)
        {
            throw new FormatException("Expected a union value.");
        }

        if (tag)
        {
            return union.Label;
        }

        if (key is not string member || !string.Equals(member, union.Label, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Unknown union member.");
        }

        return union.Member;
    }

    /// <summary>Retains the active tag even for a null member.</summary>
    /// <param name="Label">Active tag.</param>
    /// <param name="Member">Member value.</param>
    internal sealed record Value(string Label, object? Member)
    {
        /// <inheritdoc/>
        public bool Equals(Value? other) => other is not null && SqlKeyComparer.Equal(this, other, 0);

        /// <inheritdoc/>
        public override int GetHashCode() => SqlKeyComparer.Hash(this, 0);
    }
}
