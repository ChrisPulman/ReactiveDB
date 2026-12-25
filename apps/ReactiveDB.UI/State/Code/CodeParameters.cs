// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.State.Code;

/// <summary>Parameters of a script, and the script as it is sent. Parameters without a name receive one, because each statement of a script would count them again.</summary>
internal sealed class CodeParameters
{
    /// <summary>Changed places: the offset after the change in the sent text, and how much longer the text became so far.</summary>
    private readonly List<(int End, int Shift)> _shifts = [];

    /// <summary>Initializes a new instance of the <see cref="CodeParameters"/> class.</summary>
    /// <param name="sql">Script.</param>
    private CodeParameters(string sql) => Sql = sql;

    /// <summary>Gets the parameters in the order of their first use.</summary>
    internal List<CodeParameter> Items { get; } = [];

    /// <summary>Gets the script with a name for each parameter.</summary>
    internal string Sql { get; private set; }

    /// <summary>Finds the parameters of a script.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Script.</param>
    /// <param name="variables">Variables that hold a value in the session. Variables that the script assigns are added.</param>
    /// <returns>The parameters.</returns>
    internal static CodeParameters Read(CodeSyntax syntax, string sql, ISet<string> variables)
    {
        var result = new CodeParameters(sql);
        var found = new List<CodeToken>();
        foreach (var statement in CodeStatements.Split(syntax, sql))
        {
            new CodeVariables(syntax, sql, statement, variables).Read(found);
        }

        _ = found.RemoveAll(token => variables.Contains(token.In(sql).ToString()));
        result.Add(syntax, found);
        return result;
    }

    /// <summary>Converts a place in the sent script to the place in the original one.</summary>
    /// <param name="position">Offset in <see cref="Sql"/>.</param>
    /// <returns>Offset in the script of the editor.</returns>
    internal int Original(int position)
    {
        var shift = 0;
        foreach (var (end, total) in _shifts)
        {
            if (end > position)
            {
                break;
            }

            shift = total;
        }

        return position - shift;
    }

    /// <summary>Reports whether the source understands a parameter as it is written.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="written">Parameter.</param>
    /// <returns>Whether it has a name with a mark that the source knows.</returns>
    private static bool IsUnderstood(CodeSyntax syntax, string written) =>
        written.Length > 1 && !char.IsAsciiDigit(written[1]) && syntax.Language switch
        {
            CodeLanguage.Native => written[0] is '$',
            CodeLanguage.Sqlite => true,
            CodeLanguage.PostgreSql => written[0] is '@' or ':',
            _ => written[0] is '@',
        };

    /// <summary>Names a parameter.</summary>
    /// <param name="written">Parameter as it is written.</param>
    /// <param name="prefix">Start of the names for numbers.</param>
    /// <param name="count">Number of question marks up to the parameter.</param>
    /// <returns>The parameter.</returns>
    private static CodeParameter Name(string written, string prefix, int count) => written switch
    {
        [_] => new($"{prefix}{count}", $"Parameter {count}"),
        [_, >= '0' and <= '9', ..] => new($"{prefix}{written.AsSpan(1)}", written),
        _ => new(written[1..], written),
    };

    /// <summary>Names the parameters.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="found">Parameter tokens in order.</param>
    private void Add(CodeSyntax syntax, List<CodeToken> found)
    {
        var (source, copied, count, shift) = (Sql, 0, 0, 0);
        var mark = syntax.Language is CodeLanguage.Native ? '$' : '@';
        var prefix = found.Exists(token => token.In(source)[1..].StartsWith("p", StringComparison.OrdinalIgnoreCase)) ? "parameter" : "p";
        var sent = new StringBuilder(source.Length);
        foreach (var token in found)
        {
            var written = token.In(source).ToString();
            count += written.Length == 1 ? 1 : 0;
            var parameter = Name(written, prefix, count);
            AddItem(parameter);
            if (IsUnderstood(syntax, written))
            {
                continue;
            }

            _ = sent.Append(source.AsSpan(copied, token.Start - copied)).Append(mark).Append(parameter.Key);
            copied = token.End;
            shift += parameter.Key.Length + 1 - token.Length;
            _shifts.Add((sent.Length, shift));
        }

        Sql = copied == 0 ? source : sent.Append(source.AsSpan(copied)).ToString();
    }

    /// <summary>Adds a parameter unless the script used it before.</summary>
    /// <param name="parameter">Parameter.</param>
    private void AddItem(CodeParameter parameter)
    {
        if (!Items.Exists(item => item.Key == parameter.Key))
        {
            Items.Add(parameter);
        }
    }
}
