// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Reads and writes the parts of functions as text.</summary>
internal static class RoutineText
{
    /// <summary>Kind of a function that returns a value.</summary>
    internal const string Function = "FUNCTION";

    /// <summary>Kind of a procedure.</summary>
    internal const string Procedure = "PROCEDURE";

    /// <summary>Kind of a function that triggers run.</summary>
    internal const string Trigger = "TRIGGER";

    /// <summary>Sign between a parameter and its default value.</summary>
    private const string DefaultSign = ":=";

    /// <summary>Reads parameters such as "price DECIMAL, rate := 0.2".</summary>
    /// <param name="text">Text.</param>
    /// <returns>The parameters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<RoutineParameter> Parameters(string text) => SqlList.Map(SqlParts.Split(text), static part =>
    {
        var sign = part.IndexOf(DefaultSign, StringComparison.Ordinal);
        var declared = (sign < 0 ? part : part[..sign]).Trim();
        var end = declared.IndexOf(' ', StringComparison.Ordinal);
        return new RoutineParameter(
            end < 0 ? declared : declared[..end],
            end < 0 ? null : declared[end..].Trim(),
            sign < 0 ? null : part[(sign + DefaultSign.Length)..].Trim());
    });

    /// <summary>Reads a ReactiveDB function with one form.</summary>
    /// <param name="details">Stored function.</param>
    /// <returns>The function, or null when it has several forms.</returns>
    internal static RoutineModel? Read(RoutineDetails details)
    {
        var text = details.Definition?.TrimEnd(';') ?? string.Empty;
        var returnsRows = details.Returns is not null;
        var tokens = new SqlTokens(text);
        _ = TokenSearch.Reach(ref tokens, "AS");
        var start = tokens.End;
        if (returnsRows && tokens.MoveNext() && tokens.Is("TABLE"))
        {
            start = tokens.End;
        }

        while (TokenSearch.Reach(ref tokens, ","))
        {
            if (IsForm(tokens))
            {
                return null;
            }
        }

        return new(SqlList.Map(details.Parameters, static parameter => new RoutineParameter(parameter.Name, parameter.Type.Length == 0 ? null : parameter.Type)), text[start..].Trim(), returnsRows);
    }

    /// <summary>Writes the parameters of a function.</summary>
    /// <param name="parameters">Parameters.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Write(IReadOnlyList<RoutineParameter> parameters) => SqlList.Join(parameters, static parameter =>
        $"{parameter.Name}{(parameter.Type is null ? null : $" {parameter.Type}")}{(parameter.Default is null ? null : $" {DefaultSign} {parameter.Default}")}");

    /// <summary>Writes a statement to start with.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="item">New function.</param>
    /// <param name="kind">FUNCTION, PROCEDURE or TRIGGER for a function that triggers run.</param>
    /// <returns>A complete statement.</returns>
    internal static string Template(ISqlDialect dialect, CatalogItem item, string kind)
    {
        var name = dialect.Relation(item);
        var isProcedure = kind is Procedure;
        if (dialect == SqlDialects.PostgreSql)
        {
            return kind switch
            {
                Procedure => $"CREATE PROCEDURE {name}(id integer)\nLANGUAGE sql\nAS $$\n  SELECT id;\n$$",
                Trigger => $"CREATE FUNCTION {name}() RETURNS trigger\nLANGUAGE plpgsql\nAS $$\nBEGIN\n  -- NEW is the changed row.\n  RETURN NEW;\nEND\n$$",
                _ => $"CREATE FUNCTION {name}(price numeric) RETURNS numeric\nLANGUAGE sql\nAS $$\n  SELECT price * 1.2;\n$$",
            };
        }

        if (dialect == SqlDialects.SqlServer)
        {
            return isProcedure
                ? $"CREATE PROCEDURE {name} @id INT AS\nBEGIN\n  SET NOCOUNT ON;\n  SELECT @id AS id;\nEND"
                : $"CREATE FUNCTION {name}(@price DECIMAL(18,2)) RETURNS DECIMAL(18,2) AS\nBEGIN\n  RETURN @price * 1.2;\nEND";
        }

        return isProcedure
            ? $"CREATE PROCEDURE {name}(IN id INT)\nBEGIN\n  SELECT id;\nEND"
            : $"CREATE FUNCTION {name}(price DECIMAL(18,2)) RETURNS DECIMAL(18,2)\nDETERMINISTIC\nRETURN price * 1.2";
    }

    /// <summary>Reports whether a comma separates two forms of a function.</summary>
    /// <param name="tokens">Tokens at the comma. The value is a copy.</param>
    /// <returns>Whether another form follows.</returns>
    private static bool IsForm(SqlTokens tokens) => tokens.MoveNext() && tokens.Is("(") && TokenSearch.Reach(ref tokens, ")") && tokens.MoveNext() && tokens.Is("AS");
}
