// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Supplies one invocation of a bound list expression.</summary>
/// <param name="Source">Enclosing row or lambda.</param>
/// <param name="Item">Current element.</param>
/// <param name="Index">One-based position.</param>
/// <param name="Accumulator">Previous reduction result.</param>
internal readonly record struct SqlLambda(object? Source, object? Item, int Index, object? Accumulator)
{
    /// <summary>Matches a parameter list without consuming the scalar body.</summary>
    internal static readonly Regex Header = new(
        @"\A(?:lambda\s+(?<args>[a-z_]\w*(?:\s*,\s*[a-z_]\w*)*)\s*:|(?:\(\s*(?<args>[a-z_]\w*(?:\s*,\s*[a-z_]\w*)*)\s*\)|(?<args>[a-z_]\w*))\s*->)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Two required arguments for reduction.</summary>
    private const int Pair = 2;

    /// <summary>Names whose second operand declares a parameter scope.</summary>
    private static readonly FrozenSet<string> Names = new[]
    {
        "LIST_TRANSFORM", "ARRAY_TRANSFORM", "LIST_APPLY", "ARRAY_APPLY", "LIST_FILTER", "ARRAY_FILTER", "LIST_REDUCE", "ARRAY_REDUCE",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets the names which bind a lambda argument.</summary>
    internal static IEnumerable<string> FunctionNames => Names;

    /// <summary>Identifies list functions with a lambda operand.</summary>
    /// <param name="name">Uppercase SQL identifier.</param>
    /// <returns>Whether to bind a parameter scope.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string name) => Names.Contains(name);

    /// <summary>Builds an inner scope in which parameters shadow captured names.</summary>
    /// <typeparam name="T">Enclosing row type.</typeparam>
    /// <param name="columns">Enclosing bindings.</param>
    /// <param name="names">Parameter names.</param>
    /// <param name="reduce">Whether to include an accumulator.</param>
    /// <param name="element">Known source element declaration, if available.</param>
    /// <param name="policy">Collation of the source elements.</param>
    /// <returns>Body bindings.</returns>
    /// <exception cref="FormatException">Invalid signature.</exception>
    internal static Dictionary<string, Func<SqlLambda, object?>> Scope<T>(
        Dictionary<string, Func<T, object?>> columns,
        string[] names,
        bool reduce,
        string? element = null,
        SqlTextPolicy policy = default)
    {
        var required = reduce ? Pair : 1;
        if (names.Length < required || names.Length > required + 1 || new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Invalid list lambda parameters.");
        }

        var scope = new Dictionary<string, Func<SqlLambda, object?>>(columns.Count + names.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            scope[column.Key] = SqlCollatedReader<SqlLambda>.Inherit(
                SqlDeclaredReader<SqlLambda>.Bind(frame => column.Value((T)frame.Source!), SqlTypeInspection.Declaration(column.Value)),
                SqlCollatedReader<T>.Of(column.Value));
        }

        if (reduce)
        {
            scope[names[0]] = SqlCollatedReader<SqlLambda>.Inherit(SqlProjectionReader<SqlLambda>.Bind(static frame => frame.Accumulator, element), policy);
        }

        scope[names[required - 1]] = SqlCollatedReader<SqlLambda>.Inherit(SqlDeclaredReader<SqlLambda>.Bind(SqlLambdaItemReader.Reader, element), policy);
        if (names.Length > required)
        {
            scope[names[required]] = SqlDeclaredReader<SqlLambda>.Bind(static frame => frame.Index, "INTEGER");
        }

        return scope;
    }

    /// <summary>Retains the list result declaration when the element type is known.</summary>
    /// <typeparam name="T">Enclosing row type.</typeparam>
    /// <param name="read">Bound result reader.</param>
    /// <param name="input">Input list reader.</param>
    /// <param name="body">Transformation reader.</param>
    /// <param name="filter">Whether the original elements are retained.</param>
    /// <returns>Reader with any provable result type.</returns>
    internal static Func<T, object?> BindList<T>(Func<T, object?> read, Func<T, object?> input, Func<SqlLambda, object?> body, bool filter)
    {
        if (filter)
        {
            return SqlCollatedReader<T>.Inherit(SqlDeclaredReader<T>.Bind(read, SqlCollectionDeclaration.List(input)), SqlCollatedReader<T>.Of(input));
        }

        read = SqlCollatedReader<T>.Inherit(read, SqlCollatedReader<SqlLambda>.Of(body).List());
        var element = body == SqlLambdaItemReader.Reader ? SqlCollectionDeclaration.Element(input) : SqlTypeInspection.Declaration(body);
        return element is null or "NULL"
            ? SqlStaticType.Attach(read, SqlStaticType.Of(body) is { } type ? $"{type}[]" : null)
            : SqlDeclaredReader<T>.Bind(read, $"{element}[]");
    }

    /// <summary>Retains the fold declaration only when every possible result has the same type.</summary>
    /// <typeparam name="T">Enclosing row type.</typeparam>
    /// <param name="read">Bound result reader.</param>
    /// <param name="input">Input list reader.</param>
    /// <param name="body">Accumulator expression.</param>
    /// <param name="seed">Optional initial value reader.</param>
    /// <returns>Reader with any provable result type.</returns>
    internal static Func<T, object?> BindReduce<T>(Func<T, object?> read, Func<T, object?> input, Func<SqlLambda, object?> body, Func<T, object?>? seed)
    {
        read = SqlCollatedReader<T>.Inherit(read, SqlCollatedReader<SqlLambda>.Of(body));
        var element = SqlCollectionDeclaration.Element(input);
        var result = SqlTypeInspection.Declaration(body);
        var initial = seed is null ? element : SqlTypeInspection.Declaration(seed);
        if (element is null || (initial != "NULL" && !element.Equals(initial, StringComparison.OrdinalIgnoreCase)))
        {
            return read;
        }

        return element.Equals(result, StringComparison.OrdinalIgnoreCase)
            ? SqlDeclaredReader<T>.Bind(read, element)
            : SqlStaticType.Attach(read, SqlStaticType.Of(body) == element ? element : null);
    }

    /// <summary>Applies a transformation or predicate to a list in source order.</summary>
    /// <param name="source">Enclosing row.</param>
    /// <param name="items">Input list.</param>
    /// <param name="body">Bound expression.</param>
    /// <param name="filter">Whether to retain elements by predicate.</param>
    /// <param name="projection">Optional transformation for elements retained by a predicate.</param>
    /// <returns>Read-only output list.</returns>
    /// <exception cref="FormatException">Predicate returned a non-Boolean value.</exception>
    internal static object Apply(object? source, IList items, Func<SqlLambda, object?> body, bool filter, Func<SqlLambda, object?>? projection = null)
    {
        var result = new object?[items.Count];
        var count = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var frame = new SqlLambda(source, item, i + 1, null);
            var value = body(frame);
            if (!filter)
            {
                result[count] = value;
                count++;
            }
            else if (value is true)
            {
                result[count] = projection is null ? item : projection(frame);
                count++;
            }
            else if (value is not null && value is not bool)
            {
                throw new FormatException("Expected a Boolean list predicate.");
            }
        }

        Array.Resize(ref result, count);
        return Array.AsReadOnly(result);
    }

    /// <summary>Folds elements from left to right.</summary>
    /// <param name="source">Enclosing row.</param>
    /// <param name="items">Input list.</param>
    /// <param name="body">Bound expression.</param>
    /// <param name="seeded">Whether an initial value was supplied.</param>
    /// <param name="seed">Initial value, including explicit null.</param>
    /// <returns>Last accumulated value.</returns>
    /// <exception cref="InvalidOperationException">Empty input without an initial value.</exception>
    internal static object? Reduce(object? source, IList items, Func<SqlLambda, object?> body, bool seeded, object? seed)
    {
        if (!seeded && items.Count == 0)
        {
            throw new InvalidOperationException("An empty list requires an initial value.");
        }

        var result = seeded ? seed : items[0];
        for (var i = seeded ? 0 : 1; i < items.Count; i++)
        {
            result = body(new(source, items[i], i + 1, result));
        }

        return result;
    }
}
