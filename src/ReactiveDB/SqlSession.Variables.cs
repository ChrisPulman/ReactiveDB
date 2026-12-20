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

    /// <summary>Recognizes a parenthesized query assignment before scalar session dispatch.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether a query assignment must be evaluated asynchronously.</returns>
    internal static bool IsQueryVariable(string sql) => QueryVariable(sql) is not null;

    /// <summary>Evaluates a scalar query completely before publishing its session value.</summary>
    /// <param name="sql">Assignment statement.</param>
    /// <param name="transaction">Binder over the current staged tables.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Whether the statement was a query assignment.</returns>
    /// <exception cref="FormatException">The query has multiple columns or rows.</exception>
    internal async ValueTask<bool> TryApplyQueryVariableAsync(string sql, DatabaseTransaction transaction, CancellationToken token)
    {
        var assignment = QueryVariable(sql);
        if (assignment is null)
        {
            return false;
        }

        token.ThrowIfCancellationRequested();
        var result = transaction.BindSql(assignment.Value.Query, token);
        if (result.Names.Length != 1)
        {
            throw new FormatException("SET VARIABLE requires a scalar subquery with one column.");
        }

        object? value = null;
        await using (var cursor = result.Rows.GetAsyncEnumerator(token))
        {
            if (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                value = cursor.Current[result.Names[0]];
                if (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    throw new FormatException("SET VARIABLE scalar subquery returned multiple rows.");
                }
            }
        }

        token.ThrowIfCancellationRequested();
        lock (_sessionGate)
        {
            token.ThrowIfCancellationRequested();
            (_variables ??= CreateRegistry<object?>())[assignment.Value.Name] = value;
        }

        return true;
    }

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

    /// <summary>Extracts a query assignment without interpreting scalar expressions.</summary>
    /// <param name="sql">Complete statement.</param>
    /// <returns>The variable name and enclosed query, or null.</returns>
    private static (string Name, string Query)? QueryVariable(string sql)
    {
        if (!sql.AsSpan().TrimStart().StartsWith("SET", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = VariableStatement.Match(SqlComments.Normalize(sql));
        if (!match.Success || !match.Groups["set"].Success)
        {
            return null;
        }

        var expression = match.Groups["value"].Value.TrimEnd().TrimEnd(';').Trim();
        if (expression is not ['(', .., ')'])
        {
            return null;
        }

        var query = expression[1..^1].Trim();
        var text = query.AsSpan();
        return text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("VALUES", StringComparison.OrdinalIgnoreCase) ? (match.Groups["name"].Value, query) : null;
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
