// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds the default values of parameters in the text of a function or procedure, because the catalog of SQL Server does not list them.</summary>
internal static class SqlServerParameters
{
    /// <summary>Adds the default values.</summary>
    /// <param name="parameters">Parameters.</param>
    /// <param name="definition">Text of the function or procedure.</param>
    /// <returns>The parameters with their default values.</returns>
    internal static List<ParameterModel> WithDefaults(List<ParameterModel> parameters, string definition)
    {
        if (parameters.Count == 0)
        {
            return parameters;
        }

        var defaults = Read(definition);
        return parameters.ConvertAll(parameter => defaults.TryGetValue(parameter.Name, out var value) ? parameter with { Default = value } : parameter);
    }

    /// <summary>Reads the text between the name and the body.</summary>
    /// <param name="definition">Text of the function or procedure.</param>
    /// <returns>Default values as they are written, by parameter.</returns>
    private static Dictionary<string, string> Read(string definition)
    {
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tokens = new SqlTokens(definition) { HasLists = false };
        var (name, depth, start) = (string.Empty, 0, -1);
        var isNamed = false;
        while (tokens.MoveNext())
        {
            if (tokens.Is("@"))
            {
                _ = tokens.MoveNext();
                (name, depth, start) = ($"@{tokens.Current}", tokens.Depth, -1);
                isNamed = true;
                continue;
            }

            // AS can also stand between the name of a parameter and its type.
            if (name.Length != 0 && !isNamed && EndsParameters(tokens.Current))
            {
                break;
            }

            isNamed = false;
            if (tokens.Is("="))
            {
                start = tokens.End;
            }
            else if (tokens.Depth < depth || EndsValue(tokens.Current))
            {
                start = -1;
            }
            else if (start >= 0)
            {
                defaults[name] = definition[start..tokens.End].Trim();
            }
        }

        return defaults;
    }

    /// <summary>Reports whether a word follows the last parameter.</summary>
    /// <param name="word">Word.</param>
    /// <returns>Whether the parameters are complete.</returns>
    private static bool EndsParameters(ReadOnlySpan<char> word) =>
        word.Equals("AS", StringComparison.OrdinalIgnoreCase)
        || word.Equals("WITH", StringComparison.OrdinalIgnoreCase)
        || word.Equals("FOR", StringComparison.OrdinalIgnoreCase)
        || word.Equals("RETURNS", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reports whether a word or comma follows the default value of a parameter.</summary>
    /// <param name="word">Word or sign.</param>
    /// <returns>Whether the value is complete.</returns>
    private static bool EndsValue(ReadOnlySpan<char> word) =>
        word is ","
        || word.Equals("OUT", StringComparison.OrdinalIgnoreCase)
        || word.Equals("OUTPUT", StringComparison.OrdinalIgnoreCase)
        || word.Equals("READONLY", StringComparison.OrdinalIgnoreCase);
}
