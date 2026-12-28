// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Derives the declared type of a bound expression without reading rows.</summary>
internal static class SqlStaticType
{
    /// <summary>Declaration of a value that is always null.</summary>
    internal const string Untyped = "NULL";

    /// <summary>Finds the type every non-null result of an expression has.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="reader">Bound expression.</param>
    /// <returns>Declaration, or null when the type depends on row values.</returns>
    internal static string? Of<T>(Func<T, object?> reader) =>
        SqlProjectionReader<T>.ResultType(reader.Target) ?? SqlTypeInspection.Declaration(reader) ?? reader.Target switch
        {
            SqlBinaryReader<T> binary => SqlOperatorType.Resolve(Of(binary.Left), Of(binary.Right), binary.Operation),
            SqlStructReader<T> record => record.StaticDeclaration(),
            _ => null,
        };

    /// <summary>Attaches a type to an expression that has none and leaves its evaluation unchanged.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="reader">Bound expression.</param>
    /// <param name="type">Declaration or null.</param>
    /// <returns>Expression visible to projections with its type.</returns>
    internal static Func<T, object?> Attach<T>(Func<T, object?> reader, string? type) =>
        type is null || reader.Target is ISqlStruct ? reader : SqlProjectionReader<T>.Bind(reader, type);

    /// <summary>Finds the type that holds each alternative without losing digits.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="alternatives">Possible results.</param>
    /// <returns>Common declaration, or null when a CAST has to choose it.</returns>
    internal static string? Common<T>(List<Func<T, object?>> alternatives)
    {
        var common = Untyped;
        foreach (var alternative in alternatives)
        {
            if (Of(alternative) is not { } type || Widen(common, type) is not { } widened)
            {
                return null;
            }

            common = widened;
        }

        return common;
    }

    /// <summary>Finds the type of a list with one element per operand.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="items">Element expressions.</param>
    /// <returns>List declaration or null.</returns>
    internal static string? List<T>(List<Func<T, object?>> items) => Common(items) is { } element ? $"{element}[]" : null;

    /// <summary>Removes list dimensions from a declaration.</summary>
    /// <param name="type">Declaration or null.</param>
    /// <param name="depth">Maximum number of dimensions to remove.</param>
    /// <returns>Element declaration, or null for another type.</returns>
    internal static string? Element(string? type, int depth = 1)
    {
        if (type?.EndsWith(']') != true)
        {
            return null;
        }

        while (depth > 0 && type.EndsWith(']'))
        {
            type = type[..type.LastIndexOf('[')];
            depth--;
        }

        return type;
    }

    /// <summary>Finds a type for two alternatives; a number with too many digits for it raises an error instead of being rounded.</summary>
    /// <param name="left">Prior type.</param>
    /// <param name="right">Next type.</param>
    /// <returns>Common declaration or null.</returns>
    private static string? Widen(string left, string right) =>
        SqlSetType.Widen(left, right) ?? (SqlOperatorType.IsNumber(left) && SqlOperatorType.IsNumber(right) ? SqlSetType.Common(left, right) : null);
}
