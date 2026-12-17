// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Portable SQL pathname operations.</summary>
internal static class SqlPathFunctions
{
    /// <summary>Two optional arguments.</summary>
    private const int Pair = 2;

    /// <summary>Filename function identifier.</summary>
    private const string FilenameFunction = "PARSE_FILENAME";

    /// <summary>Maximum filename arity.</summary>
    private const int Triple = 3;

    /// <summary>Binds pathname readers.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("PARSE_PATH" or FilenameFunction or "PARSE_DIRNAME" or "PARSE_DIRPATH"))
        {
            return null;
        }

        if (args.Count < 1 || args.Count > (name == FilenameFunction ? Triple : Pair))
        {
            throw new FormatException("Invalid pathname arguments.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = args[i](row);
            }

            return Evaluate(name, values);
        };
    }

    /// <summary>Evaluates a pathname.</summary>
    /// <param name="name">Function.</param>
    /// <param name="args">Values.</param>
    /// <returns>Result.</returns>
    private static object? Evaluate(string name, object?[] args)
    {
        if (args[0] is null)
        {
            return null;
        }

        var separators = Separators(name, args);
        var path = SqlMath.Text(args[0])!;
        if (name == "PARSE_PATH")
        {
            return Components(path, separators);
        }

        var last = path.LastIndexOfAny(separators);
        if (name == "PARSE_DIRPATH")
        {
            if (last == 0 && path.Length == 1)
            {
                return path;
            }

            return last < 0 ? string.Empty : path[..last];
        }

        if (name == "PARSE_DIRNAME")
        {
            var first = path.IndexOfAny(separators);
            if (first == 0)
            {
                return path[..1];
            }

            return first < 0 ? string.Empty : path[..first];
        }

        return Filename(path[(last + 1)..], args);
    }

    /// <summary>Splits a path.</summary>
    /// <param name="path">Path.</param>
    /// <param name="separators">Separators.</param>
    /// <returns>Components.</returns>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?> Components(string path, char[] separators)
    {
        var parts = new List<object?>();
        foreach (var component in path.Split(separators, StringSplitOptions.RemoveEmptyEntries))
        {
            parts.Add(component);
        }

        if (path.Length > 0 && Array.IndexOf(separators, path[0]) >= 0)
        {
            parts.Insert(0, path[..1]);
        }

        return parts.AsReadOnly();
    }

    /// <summary>Reads separator options.</summary>
    /// <param name="name">Function.</param>
    /// <param name="args">Values.</param>
    /// <returns>Separators.</returns>
    private static char[] Separators(string name, object?[] args)
    {
        var modeIndex = name == FilenameFunction && args.Length > 1 && args[1] is not string ? Pair : 1;
        var mode = args.Length > modeIndex ? SqlMath.Text(args[modeIndex]) : "both_slash";
        char[] separators = mode switch
        {
            "both_slash" => ['/', '\\'],
            "forward_slash" => ['/'],
            "backslash" => ['\\'],
            "system" => [Path.DirectorySeparatorChar],
            _ => ['/', '\\'],
        };
        return separators;
    }

    /// <summary>Trims an optional extension.</summary>
    /// <param name="result">Basename.</param>
    /// <param name="args">Options.</param>
    /// <returns>Filename.</returns>
    private static string Filename(string result, object?[] args)
    {
        if (args.Length > 1 && args[1] is true)
        {
            var extension = result.LastIndexOf('.');
            if (extension >= 0)
            {
                result = result[..extension];
            }
        }

        return result;
    }
}
