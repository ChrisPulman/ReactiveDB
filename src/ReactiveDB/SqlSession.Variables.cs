// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Typed session variables shared by statements on one handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Serializes variable reads and changes.</summary>
    private readonly Lock _variableGate = new();

    /// <summary>Case insensitive variable names.</summary>
    private readonly Dictionary<string, object?> _variables = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Recognizes complete variable commands.</summary>
    private static readonly Regex VariableStatement = new(
        @"\A\s*(?:(?<set>SET)\s+VARIABLE\s+(?<name>\w+)\s*=\s*(?<value>.+?)|RESET\s+VARIABLE\s+(?<name>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads a variable, returning SQL null for missing names.</summary>
    /// <param name="name">Variable name.</param>
    /// <returns>The stored typed value.</returns>
    internal object? Variable(object? name)
    {
        if (name is null)
        {
            return null;
        }

        if (name is not string key)
        {
            throw new FormatException("GETVARIABLE requires a string name.");
        }

        lock (_variableGate)
        {
            return _variables.GetValueOrDefault(key);
        }
    }

    /// <summary>Applies a variable assignment or reset.</summary>
    /// <param name="sql">Complete statement.</param>
    /// <returns>Whether the statement was recognized.</returns>
    private bool TryApplyVariable(string sql)
    {
        var match = VariableStatement.Match(sql);
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["name"].Value;
        if (!match.Groups["set"].Success)
        {
            lock (_variableGate)
            {
                _variables.Remove(name);
            }

            return true;
        }

        var expression = match.Groups["value"].Value.TrimEnd().TrimEnd(';');
        var value = new SqlExpression<object?>(expression, [], true).Bind()(null);
        lock (_variableGate)
        {
            _variables[name] = value;
        }

        return true;
    }
}
