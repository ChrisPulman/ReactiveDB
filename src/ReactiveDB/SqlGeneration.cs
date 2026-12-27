// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds deterministic generated expressions in dependency order.</summary>
internal static class SqlGeneration
{
    /// <summary>Resolves generated columns after all declarations are available.</summary>
    /// <param name="columns">Columns in physical declaration order.</param>
    /// <returns>Generated evaluators in topological order.</returns>
    /// <exception cref="FormatException">A dependency cycle or unsupported expression exists.</exception>
    internal static (int Position, Func<SqlRecord, object?> Evaluate)[] Bind(SqlColumn[] columns)
    {
        const byte complete = 2;
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < columns.Length; index++)
        {
            names.Add(columns[index].Name, index);
        }

        var state = new byte[columns.Length];
        var result = new List<(int Position, Func<SqlRecord, object?> Evaluate)>();
        for (var index = 0; index < columns.Length; index++)
        {
            Visit(index);
        }

        return result.ToArray();

        void Visit(int position)
        {
            var column = columns[position];
            if (column.GeneratedExpression is not { } expression || state[position] == complete)
            {
                return;
            }

            if (state[position] == 1)
            {
                throw new FormatException($"Generated column dependency cycle at '{SqlQuotedNames.Decode(column.Name)}'.");
            }

            state[position] = 1;
            Dependencies(column, expression);
            result.Add((position, BindReader(columns, column, expression)));
            state[position] = complete;
        }

        void Dependencies(SqlColumn column, string expression)
        {
            Validate(expression);
            var rest = expression.AsSpan().TrimStart();
            while (!rest.IsEmpty)
            {
                var token = SqlScalarToken.Read(rest);
                rest = rest[token.Length..].TrimStart();
                var name = SqlIdentifier.Decode(token).Split('.')[0];
                if (rest.StartsWith("(", StringComparison.Ordinal))
                {
                    continue;
                }

                if (names.TryGetValue(name, out var dependency))
                {
                    Visit(dependency);
                    column.Depend(columns[dependency]);
                }
                else if (SqlExtensionTypes.IsName(name))
                {
                    column.DependOnCodec();
                }
            }
        }
    }

    /// <summary>Binds a reader after all its inputs have known types.</summary>
    /// <param name="columns">Available fields.</param>
    /// <param name="column">Result field.</param>
    /// <param name="expression">Generation expression.</param>
    /// <returns>Bound expression.</returns>
    /// <exception cref="FormatException">An explicit type is required.</exception>
    private static Func<SqlRecord, object?> BindReader(SqlColumn[] columns, SqlColumn column, string expression)
    {
        var bindings = new Dictionary<string, Func<SqlRecord, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < columns.Length; index++)
        {
            var offset = index;
            bindings.Add(columns[index].Name, columns[index].BindField(row => row.Values[offset]));
        }

        var read = new SqlExpression<SqlRecord>(expression, bindings).BindWithMetadata();
        if (column.Inferred)
        {
            var declaration = SqlProjectionReader<SqlRecord>.ResultType(read.Target) ?? SqlCastReader<SqlRecord>.TypeOf(read.Target);
            column.Infer(declaration ?? throw new FormatException($"Cannot infer generated column '{SqlQuotedNames.Decode(column.Name)}'. Declare its type explicitly."));
        }

        return read;
    }

    /// <summary>Rejects stateful calls and relational constructs before scalar binding.</summary>
    /// <param name="expression">Stored scalar SQL.</param>
    /// <exception cref="FormatException">The expression cannot be evaluated deterministically.</exception>
    private static void Validate(string expression)
    {
        if (SqlCteSafety.RequiresMaterialization(expression, null))
        {
            throw new FormatException("Generated expressions cannot contain volatile functions or side effects.");
        }

        foreach (var token in SqlTokens.Tokenize(expression))
        {
            if (token.Kind != SqlTokenKind.Word)
            {
                continue;
            }

            var word = SqlTokens.Text(expression, token).ToUpperInvariant();
            if (word is "SELECT" or "OVER" || word.StartsWith("CURRENT_", StringComparison.Ordinal) || word is "NOW" or "TODAY" or "GET_CURRENT_TIMESTAMP")
            {
                throw new FormatException("Generated expressions cannot contain subqueries, windows or session state.");
            }
        }
    }
}
