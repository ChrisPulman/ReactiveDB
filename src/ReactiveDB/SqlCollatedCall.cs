// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Decides for each scalar function whether a collated argument is used, passed on or rejected.</summary>
internal static class SqlCollatedCall
{
    /// <summary>Functions that compare or search text in a way that has no collated meaning.</summary>
    private static readonly FrozenSet<string> Rejected = (
        "INSTR STRPOS POSITION REPLACE TRANSLATE STRING_SPLIT STR_SPLIT STRING_TO_ARRAY SPLIT SPLIT_PART "
        + "REGEXP_MATCHES REGEXP_FULL_MATCH REGEXP_EXTRACT REGEXP_EXTRACT_ALL REGEXP_REPLACE STRING_SPLIT_REGEX STR_SPLIT_REGEX REGEXP_SPLIT_TO_ARRAY "
        + "LEVENSHTEIN EDITDIST3 DAMERAU_LEVENSHTEIN HAMMING MISMATCHES JACCARD JARO_SIMILARITY JARO_WINKLER_SIMILARITY JSON_CONTAINS ICU_SORT_KEY "
        + "LIST_SORT ARRAY_SORT LIST_REVERSE_SORT ARRAY_REVERSE_SORT LIST_GRADE_UP ARRAY_GRADE_UP GRADE_UP LIST_DISTINCT ARRAY_DISTINCT LIST_UNIQUE ARRAY_UNIQUE "
        + "LIST_INTERSECT ARRAY_INTERSECT LIST_ZIP ARRAY_ZIP "
        + "MAP MAP_FROM_ENTRIES MAP_CONCAT MAP_CONTAINS MAP_CONTAINS_ENTRY MAP_CONTAINS_VALUE MAP_EXTRACT MAP_EXTRACT_VALUE ELEMENT_AT SWITCH "
        + "STRUCT_EXTRACT STRUCT_EXTRACT_AT STRUCT_VALUES STRUCT_CONTAINS STRUCT_POSITION STRUCT_INDEXOF UNION_EXTRACT").Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>List reductions that select elements or do not compare them.</summary>
    private static readonly FrozenSet<string> Reductions = "FIRST LAST ANY_VALUE LIST COUNT STRING_AGG".Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Functions that return their arguments or elements of them.</summary>
    private static readonly FrozenDictionary<string, Result> Results = Shapes(
        (Result.Operand, "TRY CONSTANT_OR_NULL LIST_LIST LIST_ARRAY_AGG"),
        (Result.Element, "LIST_EXTRACT LIST_ELEMENT ARRAY_EXTRACT FLATTEN LIST_FIRST LIST_ARBITRARY LIST_LAST LIST_ANY_VALUE"),
        (Result.Parts, "LIST_SLICE ARRAY_SLICE LIST_REVERSE ARRAY_REVERSE LIST_SELECT ARRAY_SELECT LIST_WHERE ARRAY_WHERE ARRAY_POP_BACK ARRAY_POP_FRONT"),
        (Result.Parts, "LIST_CONCAT LIST_CAT ARRAY_CONCAT ARRAY_CAT"),
        (Result.Values, "LIST_VALUE LIST_PACK ARRAY_VALUE UNPIVOT_LIST"),
        (Result.Appended, "LIST_APPEND ARRAY_APPEND ARRAY_PUSH_BACK ARRAY_PUSH_FRONT LIST_RESIZE ARRAY_RESIZE"),
        (Result.Prepended, "LIST_PREPEND ARRAY_PREPEND"),
        (Result.Tuple, "ROW"),
        (Result.Struct, "STRUCT_CONCAT"));

    /// <summary>Functions that search a list for elements.</summary>
    private static readonly FrozenSet<string> Searches = (
        "LIST_CONTAINS ARRAY_CONTAINS LIST_HAS ARRAY_HAS LIST_POSITION ARRAY_POSITION LIST_INDEXOF ARRAY_INDEXOF "
        + "LIST_HAS_ANY ARRAY_HAS_ANY LIST_HAS_ALL ARRAY_HAS_ALL").Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Relation between a result and the arguments it contains.</summary>
    private enum Result
    {
        /// <summary>The first argument.</summary>
        Operand = 0,

        /// <summary>An element of the first argument.</summary>
        Element = 1,

        /// <summary>A list with elements of the arguments.</summary>
        Parts = 2,

        /// <summary>A list of the arguments.</summary>
        Values = 3,

        /// <summary>The first argument followed by the last one.</summary>
        Appended = 4,

        /// <summary>The second argument preceded by the first one.</summary>
        Prepended = 5,

        /// <summary>A tuple of the arguments.</summary>
        Tuple = 6,

        /// <summary>A struct with the fields of the arguments.</summary>
        Struct = 7,
    }

    /// <summary>Checks whether any argument can carry a collation.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Whether the call needs collation rules.</returns>
    internal static bool Applies<T>(List<Func<T, object?>> args)
    {
        foreach (var read in args)
        {
            if (SqlCollatedReader<T>.Of(read).IsDefined)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Binds a function with a collated argument.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <param name="bind">Binds the ordinary function.</param>
    /// <returns>Bound function.</returns>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args, Func<string, List<Func<T, object?>>, Func<T, object?>> bind)
    {
        const int pair = 2;
        if (Searches.Contains(name) && args.Count == pair)
        {
            return SqlCollatedSearch.Bind(name, args);
        }

        return IsRejected(name, args.Count)
            ? bind(name, args.ConvertAll(read => Reject(name, read)))
            : SqlCollatedReader<T>.Inherit(bind(name, args), Returned(name, args));
    }

    /// <summary>Rejects an argument with a collation that a function cannot use.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="read">Argument reader.</param>
    /// <returns>The argument, or an argument that checks the collation of an enclosing row first.</returns>
    internal static Func<T, object?> Reject<T>(string name, Func<T, object?> read)
    {
        var policy = SqlCollatedReader<T>.Of(read);
        if (policy.Deferred is null)
        {
            Reject(name, policy.Fixed);
            return read;
        }

        return row =>
        {
            Reject(name, policy.Current);
            return read(row);
        };
    }

    /// <summary>Rejects a collation other than the comparison of the original text.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="policy">Collation, or null.</param>
    /// <exception cref="FormatException">The function does not support the collation.</exception>
    internal static void Reject(string name, SqlCollation? policy)
    {
        if (policy is not null && !ReferenceEquals(policy, SqlCollation.Binary))
        {
            throw new FormatException($"{name} does not support the {policy.Name} collation. Use COLLATE binary to compare the original text.");
        }
    }

    /// <summary>Finds the text transform of a collated search inside text.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="policy">Common collation of the operands.</param>
    /// <returns>Transform applied to both operands, or null when no operand has a collation.</returns>
    internal static Func<string, string>? Transform(string name, SqlTextPolicy policy)
    {
        if (!policy.IsDefined)
        {
            return null;
        }

        if (policy.Deferred is null)
        {
            return Characters(name, policy.Fixed!).Transform;
        }

        return text => policy.Current is { } current ? Characters(name, current).Transform(text) : text;
    }

    /// <summary>Requires a collation that compares transformed characters one by one.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="policy">Collation of the operands.</param>
    /// <returns>Supported collation.</returns>
    private static SqlCollation Characters(string name, SqlCollation policy)
    {
        if (policy.IsLocale || policy.IsNested)
        {
            Reject(name, policy);
        }

        return policy;
    }

    /// <summary>Finds the collation of a function that returns its arguments or their elements.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Collation of the result, or none for a new value.</returns>
    private static SqlTextPolicy Returned<T>(string name, List<Func<T, object?>> args)
    {
        Result? result = Results.TryGetValue(name, out var found) ? found : null;
        return result switch
        {
            null => default,
            Result.Operand => SqlCollatedReader<T>.Of(args[0]),
            Result.Element => SqlCollatedReader<T>.Of(args[0]).Element(),
            Result.Parts => SqlCollatedReader<T>.Resolve([.. args]).Element().List(),
            Result.Values => SqlCollatedReader<T>.Resolve([.. args]).List(),
            Result.Appended => SqlTextPolicy.Combine(SqlCollatedReader<T>.Of(args[0]), SqlCollatedReader<T>.Of(args[^1]).List()),
            Result.Prepended => SqlTextPolicy.Combine(SqlCollatedReader<T>.Of(args[1]), SqlCollatedReader<T>.Of(args[0]).List()),
            Result.Tuple => Tuple(args),
            _ => SqlCollatedReader<T>.Resolve([.. args]),
        };
    }

    /// <summary>Indexes the functions of each result relation.</summary>
    /// <param name="groups">Relations with space-separated function names.</param>
    /// <returns>Relation by function name.</returns>
    private static FrozenDictionary<string, Result> Shapes(params ReadOnlySpan<(Result Result, string Names)> groups)
    {
        var shapes = new Dictionary<string, Result>(StringComparer.Ordinal);
        foreach (var (result, names) in groups)
        {
            foreach (var name in names.Split(' '))
            {
                shapes.Add(name, result);
            }
        }

        return shapes.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Finds the collation of a tuple with a collated field.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="fields">Field readers.</param>
    /// <returns>Collation of the tuple.</returns>
    private static SqlTextPolicy Tuple<T>(List<Func<T, object?>> fields)
    {
        SqlTextPolicy policy = default;
        foreach (var field in fields)
        {
            policy = SqlTextPolicy.Combine(policy, SqlCollatedReader<T>.Of(field).Field());
        }

        return policy;
    }

    /// <summary>Checks whether a function rejects collated arguments.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="count">Number of arguments.</param>
    /// <returns>Whether the collation has no meaning.</returns>
    private static bool IsRejected(string name, int count) =>
        Rejected.Contains(name)
        || (count > 1 && name.EndsWith("TRIM", StringComparison.Ordinal))
        || SqlListAggregate.IsNamed(name)
        || (SqlListAggregate.Operation(name) is { } operation && !Reductions.Contains(operation));
}
