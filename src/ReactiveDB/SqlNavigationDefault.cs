// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reconciles a navigated value with its default before any row is read.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal static class SqlNavigationDefault<T>
{
    /// <summary>Declares one result type for both sources and converts the side that changes.</summary>
    /// <param name="value">Navigated expression, replaced when it needs promotion.</param>
    /// <param name="fallback">Default expression, replaced when it needs promotion.</param>
    /// <returns>The shared declaration, VARIANT when no common type holds both, or null when only an undeclared value remains.</returns>
    internal static string? Bind(ref Func<T, object?> value, ref Func<T, object?>? fallback)
    {
        if (fallback is null)
        {
            return SqlCastReader<T>.TypeOf(value.Target);
        }

        var source = Declaration(value);
        if (fallback.Target is SqlLiteralReader<T> { Value: string text } && source is not null && Adopt(source, text) is { } literal)
        {
            fallback = literal.Read;
            return source;
        }

        var other = Declaration(fallback);
        if (other == "NULL")
        {
            return source;
        }

        if (source is null || other is null || SqlSetType.Widen(source, other) is not { } common)
        {
            return SqlVariantTypes.Declaration;
        }

        value = Promote(value, source, common);
        fallback = Promote(fallback, other, common);
        return common;
    }

    /// <summary>Reads projection metadata, the general declaration or the width of integer arithmetic.</summary>
    /// <param name="read">Bound operand.</param>
    /// <returns>Known declaration or null.</returns>
    private static string? Declaration(Func<T, object?> read) =>
        SqlProjectionReader<T>.ResultType(read.Target)
        ?? SqlCastReader<T>.TypeOf(read.Target)
        ?? (read.Target is SqlBinaryReader<T> { Operation: "+" or "-" or "*" } arithmetic
            ? SqlMath.IntegralType(Declaration(arithmetic.Left), Declaration(arithmetic.Right))
            : null);

    /// <summary>Converts a text literal once when the value type accepts it.</summary>
    /// <param name="type">Declared value type.</param>
    /// <param name="text">Default literal.</param>
    /// <returns>Typed literal, or null when the text does not belong to the value type.</returns>
    private static SqlLiteralReader<T>? Adopt(string type, string text)
    {
        if (type is "NULL" or SqlVariantTypes.Declaration)
        {
            return null;
        }

        try
        {
            return Converter(type)(text) is { } value ? new(value) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Wraps an operand only when its declaration differs from the shared type.</summary>
    /// <param name="read">Bound operand.</param>
    /// <param name="source">Operand declaration.</param>
    /// <param name="target">Shared declaration.</param>
    /// <returns>Original or converting reader.</returns>
    private static Func<T, object?> Promote(Func<T, object?> read, string source, string target) =>
        source == "NULL" || source.Equals(target, StringComparison.OrdinalIgnoreCase) ? read : new SqlCastReader<T>(read, Converter(target), target, false).Read;

    /// <summary>Resolves scalar, collection and record conversions.</summary>
    /// <param name="target">Shared declaration.</param>
    /// <returns>Value converter.</returns>
    private static Func<object, object?> Converter(string target) =>
        SqlSetStruct.IsStruct(target) ? new SqlColumn($"item {SqlOrigin.Resolve(target)}", [], [], 0, true).ConvertValue : SqlSetType.Converter(target);
}
