// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Replaces matching declarations throughout nested SQL values.</summary>
internal static class SqlReplaceType
{
    /// <summary>Binds a recursive conversion without evaluating type references.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Value, source type reference and target type reference.</param>
    /// <returns>Reader retaining the converted declaration.</returns>
    /// <exception cref="FormatException">Invalid arguments or unsupported conversion.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        const int arity = 3;
        if (args.Count != arity)
        {
            throw new FormatException("REPLACE_TYPE requires exactly three arguments.");
        }

        foreach (var argument in args)
        {
            ArgumentNullException.ThrowIfNull(argument);
        }

        var source = Reference(args[1]);
        var target = Reference(args[2]);
        var input = args[0];
        var declaration = SqlCastReader<T>.TypeOf(input.Target);
        if (declaration is null)
        {
            return row =>
            {
                var value = input(row);
                if (value is null)
                {
                    return null;
                }

                SqlInferredType inferred = default;
                inferred.Observe(value, 0);
                return Convert(inferred.Declaration(), source, target).ConvertValue(value);
            };
        }

        if (declaration == "NULL")
        {
            return input;
        }

        var column = Convert(declaration, source, target);
        return SqlDeclaredReader<T>.Bind(row => column.ConvertValue(input(row)), column.TypeName);
    }

    /// <summary>Reads the type of a reference without invoking its reader.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="reader">Reference expression.</param>
    /// <returns>Canonical declaration.</returns>
    /// <exception cref="FormatException">Reference has no declared type.</exception>
    private static string Reference<T>(Func<T, object?> reader)
    {
        var declaration = SqlCastReader<T>.TypeOf(reader.Target);
        return declaration is null or "NULL"
            ? throw new FormatException("REPLACE_TYPE requires declared source and target types.")
            : SqlLogicalType.Parse(declaration).Name;
    }

    /// <summary>Creates the strict converter for the replaced declaration.</summary>
    /// <param name="declaration">Input declaration.</param>
    /// <param name="source">Canonical source declaration.</param>
    /// <param name="target">Canonical replacement declaration.</param>
    /// <returns>Bound column converter.</returns>
    private static SqlColumn Convert(string declaration, string source, string target) =>
        new($"value {Replace(SqlLogicalType.Parse(declaration), source, SqlLogicalType.Parse(target))}", [], []);

    /// <summary>Rewrites complete type nodes while preserving field names and dimensions.</summary>
    /// <param name="declaration">Canonical declaration.</param>
    /// <param name="source">Type to replace.</param>
    /// <param name="target">Replacement type.</param>
    /// <returns>Rewritten declaration.</returns>
    private static string Replace(SqlLogicalType declaration, string source, SqlLogicalType target)
    {
        if (declaration.Name == source)
        {
            return Replace(target, string.Empty, target);
        }

        if (declaration.BaseName is "LIST" or "ARRAY")
        {
            var suffix = declaration.Name[declaration.Name.LastIndexOf('[')..];
            return Replace(declaration.Children[0], source, target) + suffix;
        }

        if (declaration.BaseName == "STRUCT")
        {
            var fields = new string[declaration.Children.Count];
            for (var index = 0; index < fields.Length; index++)
            {
                fields[index] = $"{SqlStruct.Name(declaration.FieldNames[index])} {Replace(declaration.Children[index], source, target)}";
            }

            return $"STRUCT({string.Join(", ", fields)})";
        }

        return declaration.Name;
    }
}
