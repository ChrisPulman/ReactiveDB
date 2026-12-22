// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Resizes a list with a bounded allocation.</summary>
internal static class SqlListResize
{
    /// <summary>Minimum number of arguments.</summary>
    private const int RequiredArguments = 2;

    /// <summary>Maximum number of arguments.</summary>
    private const int MaximumArguments = 3;

    /// <summary>Binds the list, size and optional fill expressions.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Result reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count is < RequiredArguments or > MaximumArguments)
        {
            throw new FormatException($"Invalid arguments for {name}.");
        }

        var declaration = SqlCollectionDeclaration.List(args[0]);
        if (args.Count == MaximumArguments && args[RequiredArguments].Target is not SqlLiteralReader<T> { Value: null }
            && !string.Equals(SqlCollectionDeclaration.Element(args[0]), SqlTypeInspection.Declaration(args[RequiredArguments]), StringComparison.OrdinalIgnoreCase))
        {
            declaration = null;
        }

        return SqlDeclaredReader<T>.Bind(row => Resize(args[0](row), args[1](row), args.Count == MaximumArguments ? args[RequiredArguments](row) : null), declaration);
    }

    /// <summary>Copies the prefix and fills any additional positions.</summary>
    /// <param name="source">Source list or null.</param>
    /// <param name="size">Requested size or null for zero.</param>
    /// <param name="fill">Value for new positions.</param>
    /// <returns>Read-only resized list or null.</returns>
    /// <exception cref="FormatException">Invalid input or size.</exception>
    private static ReadOnlyCollection<object?>? Resize(object? source, object? size, object? fill)
    {
        if (source is null)
        {
            return null;
        }

        var list = SqlList.List(source);
        var length = Size(size);
        var result = new object?[length];
        var copied = Math.Min(list.Count, length);
        for (var i = 0; i < copied; i++)
        {
            result[i] = list[i];
        }

        Array.Fill(result, fill, copied, length - copied);
        return Array.AsReadOnly(result);
    }

    /// <summary>Converts and bounds the requested size before allocating.</summary>
    /// <param name="value">Size expression.</param>
    /// <returns>Element count.</returns>
    /// <exception cref="FormatException">Size is negative or exceeds the supported maximum.</exception>
    private static int Size(object? value)
    {
        if (value is null)
        {
            return 0;
        }

        if (value is decimal precise)
        {
            if (precise < 0 || precise > Array.MaxLength)
            {
                throw new FormatException("List size is outside the supported array range.");
            }

            return (int)decimal.Round(precise, 0, MidpointRounding.AwayFromZero);
        }

        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if (!(number >= 0 && number <= Array.MaxLength))
        {
            throw new FormatException("List size is outside the supported array range.");
        }

        return (int)Math.Round(number);
    }
}
