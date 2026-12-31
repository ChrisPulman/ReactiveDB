// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves conditional result types without evaluating alternatives.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal static class SqlConditional<T>
{
    /// <summary>Promotes result readers in place before the lazy selector is published.</summary>
    /// <param name="branches">Private result expressions in selection order.</param>
    /// <param name="select">Lazy selector over the supplied expressions.</param>
    /// <returns>Reader with the combined result declaration.</returns>
    /// <exception cref="FormatException">A branch is a struct with a collated field.</exception>
    internal static Func<T, object?> Bind(List<Func<T, object?>> branches, Func<T, object?> select)
    {
        var policy = SqlCollatedReader<T>.Resolve([.. branches]);
        var reader = Select(branches, select);
        if (policy.IsDefined && reader.Target is ISqlStruct)
        {
            throw new FormatException("A conditional struct cannot have a collated field. Apply COLLATE to the selected field instead.");
        }

        return SqlCollatedReader<T>.Inherit(reader, policy);
    }

    /// <summary>Resolves the result type of the alternatives.</summary>
    /// <param name="branches">Private result expressions in selection order.</param>
    /// <param name="select">Lazy selector over the supplied expressions.</param>
    /// <returns>Reader with the combined result declaration.</returns>
    private static Func<T, object?> Select(List<Func<T, object?>> branches, Func<T, object?> select)
    {
        var types = new string[branches.Count];
        var common = "NULL";
        for (var index = 0; index < branches.Count; index++)
        {
            var target = branches[index].Target;
            var type = target is SqlLiteralReader<T> { Value: string } ? SqlSetType.TextLiteral : SqlCastReader<T>.TypeOf(target);
            if (type is null)
            {
                return SqlStaticType.Attach(SqlStructReader<T>.Choice(branches, select), SqlStaticType.Common(branches));
            }

            types[index] = type;
            common = SqlVariantTypes.Either(common, type) ?? SqlSetType.Implicit(common, type);
        }

        return Promote(branches, types, common == SqlSetType.TextLiteral ? "VARCHAR" : common, select);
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
            source == destination || source == "NULL"
            || (destination == SqlVariantTypes.Declaration && source != SqlSetType.TextLiteral)
            || (source == SqlSetType.TextLiteral && destination == "VARCHAR");
    }
}
