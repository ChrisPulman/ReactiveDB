// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves conditional result types without evaluating alternatives.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal static class SqlConditional<T>
{
    /// <summary>Distinguishes untyped text from an explicitly declared character value.</summary>
    private const string TextLiteral = "STRING_LITERAL";

    /// <summary>Promotes result readers in place before the lazy selector is published.</summary>
    /// <param name="branches">Private result expressions in selection order.</param>
    /// <param name="select">Lazy selector over the supplied expressions.</param>
    /// <returns>Reader with the combined result declaration.</returns>
    internal static Func<T, object?> Bind(List<Func<T, object?>> branches, Func<T, object?> select)
    {
        var types = new string[branches.Count];
        var common = "NULL";
        for (var index = 0; index < branches.Count; index++)
        {
            var target = branches[index].Target;
            var type = target is SqlLiteralReader<T> { Value: string } ? TextLiteral : SqlCastReader<T>.TypeOf(target);
            if (type is null)
            {
                return SqlStructReader<T>.Choice(branches, select);
            }

            types[index] = type;
            common = Merge(common, type);
        }

        return Promote(branches, types, common == TextLiteral ? "VARCHAR" : common, select);
    }

    /// <summary>Combines known declarations using implicit conditional conversions.</summary>
    /// <param name="left">Current result declaration.</param>
    /// <param name="right">Next result declaration.</param>
    /// <returns>Common result type.</returns>
    /// <exception cref="FormatException">An explicit cast is required.</exception>
    private static string Merge(string left, string right)
    {
        if (left == right || right == "NULL")
        {
            return left;
        }

        if (left is "NULL" or TextLiteral)
        {
            return right;
        }

        if (right == TextLiteral)
        {
            return left;
        }

        var common = SqlSetType.Common(left, right);
        if (common is null || !Compatible(left, right))
        {
            throw new FormatException($"Conditional branches {left} and {right} require an explicit cast.");
        }

        return common;
    }

    /// <summary>Checks compatible families after common type resolution.</summary>
    /// <param name="left">First typed value.</param>
    /// <param name="right">Second typed value.</param>
    /// <returns>Whether implicit promotion is permitted.</returns>
    private static bool Compatible(string left, string right)
    {
        if (left.EndsWith(']') || SqlSetStruct.IsStruct(left))
        {
            return true;
        }

        var a = SqlTypeInfo.Describe(left);
        var b = SqlTypeInfo.Describe(right);
        return a.Name == b.Name || (Numeric(a) && Numeric(b)) || (Temporal(a) && Temporal(b));

        static bool Numeric(in SqlTypeInfo type) => type.Radix is not null || type.Name == "BOOLEAN";

        static bool Temporal(in SqlTypeInfo type) => type.Name is "DATE" or "TIMESTAMP";
    }

    /// <summary>Wraps only alternatives requiring a conversion and retains conditional field paths.</summary>
    /// <param name="branches">Private result expressions.</param>
    /// <param name="types">Source declarations.</param>
    /// <param name="target">Resolved declaration.</param>
    /// <param name="select">Branch selector.</param>
    /// <returns>Typed selector.</returns>
    private static Func<T, object?> Promote(List<Func<T, object?>> branches, string[] types, string target, Func<T, object?> select)
    {
        SqlColumn? record = SqlSetStruct.IsStruct(target) ? new($"item {SqlOrigin.Resolve(target)}", [], [], 0, true) : null;
        Func<object, object?>? convert = null;
        for (var index = 0; index < types.Length; index++)
        {
            var source = types[index];
            if (Matches(source, target))
            {
                continue;
            }

            convert ??= record is null ? SqlSetType.Converter(target) : record.ConvertValue;
            branches[index] = new SqlCastReader<T>(branches[index], convert, target, false).Read;
        }

        return record?.Structure is { } schema ? schema.Bind(select, true) : SqlDeclaredReader<T>.Bind(select, target);

        static bool Matches(string source, string destination) =>
            source == destination || source == "NULL" || (source == TextLiteral && destination == "VARCHAR");
    }
}
