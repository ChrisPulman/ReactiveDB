// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Typed session variables shared by statements on one handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Recognizes complete variable commands.</summary>
    private static readonly Regex VariableStatement = new(
        @"\A\s*(?:(?<set>SET)\s+VARIABLE\s+(?<name>\w+)\s*=\s*(?<value>.+?)|RESET\s+VARIABLE\s+(?<name>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Serializes variable and template registry access.</summary>
    private readonly Lock _sessionGate = new();

    /// <summary>Case insensitive variable names.</summary>
    private Dictionary<string, object?>? _variables;

    /// <summary>Reads a variable, returning SQL null for missing names.</summary>
    /// <param name="name">Variable name.</param>
    /// <returns>The stored typed value.</returns>
    /// <exception cref="FormatException">The name is not a string.</exception>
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

        lock (_sessionGate)
        {
            return _variables?.GetValueOrDefault(key);
        }
    }

    /// <summary>Evaluates one scalar in this connection without projecting a result row.</summary>
    /// <param name="expression">Scalar expression.</param>
    /// <returns>Typed result.</returns>
    private object? Evaluate(string expression)
    {
        var text = expression.AsSpan().Trim();
        if (SqlConstants.IsLiteral(text))
        {
            return SqlConstants.ConvertLiteral(text);
        }

        Dictionary<string, Func<object?, object?>> bindings = new(StringComparer.OrdinalIgnoreCase) { [SqlConnectionRandom.Key] = owner.Read };
        SqlClock.MapWrite(expression, null, bindings);
        return new SqlExpression<object?>(expression, bindings, true).Bind()(null);
    }

    /// <summary>Applies a variable assignment or reset.</summary>
    /// <param name="sql">Complete statement.</param>
    /// <returns>Whether the statement was recognized.</returns>
    private bool TryApplyVariable(string sql)
    {
        var match = VariableStatement.Match(SqlComments.Normalize(sql));
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["name"].Value;
        if (!match.Groups["set"].Success)
        {
            lock (_sessionGate)
            {
                _ = _variables?.Remove(name);
            }

            return true;
        }

        var expression = match.Groups["value"].Value.TrimEnd().TrimEnd(';');
        var value = Evaluate(expression);
        lock (_sessionGate)
        {
            (_variables ??= CreateRegistry<object?>())[name] = value;
        }

        return true;
    }
}
