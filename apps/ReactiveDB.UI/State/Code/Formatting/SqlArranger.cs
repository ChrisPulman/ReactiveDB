// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.State.Code.Formatting;

/// <summary>Writes the tokens of one statement over lines: a line for each clause, and one for each part of a clause that is too long.</summary>
/// <param name="sql">Statement.</param>
/// <param name="tokens">Its tokens with comments.</param>
internal sealed class SqlArranger(string sql, List<CodeToken> tokens)
{
    /// <summary>Longest line that is kept together.</summary>
    private const int Width = 100;

    /// <summary>Longest text with a query in parentheses that is kept in one line.</summary>
    private const int QueryWidth = 60;

    /// <summary>Spaces for each level.</summary>
    private const int Step = 4;

    /// <summary>Symbols of comparisons, which get a space on both sides.</summary>
    private const string Comparisons = "=<>!";

    /// <summary>Symbols that are not part of an operator.</summary>
    private const string Marks = "(),.;[]{}";

    /// <summary>Result of the arrangement.</summary>
    private readonly StringBuilder _result = new(sql.Length);

    /// <summary>Clauses of the statement.</summary>
    private readonly SqlClauses _clauses = new(sql, tokens);

    /// <summary>Start of the present line in the result.</summary>
    private int _line;

    /// <summary>Whether nothing is written in the present line.</summary>
    private bool _isFresh = true;

    /// <summary>Arranges the statement.</summary>
    /// <returns>The text.</returns>
    internal string Arrange()
    {
        WriteQuery(0, tokens.Count, 0);
        return _result.ToString();
    }

    /// <summary>Writes clauses, each on its own line.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <param name="indent">Spaces before each line.</param>
    private void WriteQuery(int start, int end, int indent)
    {
        while (start < end)
        {
            var next = _clauses.Next(start, end);
            WriteClause(start, next, indent);
            start = next;
            if (start < end)
            {
                Break(indent);
            }
        }
    }

    /// <summary>Writes a clause in one line, or each of its parts on its own line.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <param name="indent">Spaces before the clause.</param>
    private void WriteClause(int start, int end, int indent)
    {
        if (TryWriteFlat(start, end, indent))
        {
            return;
        }

        var body = _clauses.Body(start, end);
        var (parts, isCondition) = _clauses.Divide(start, body, end);
        WriteTokens(start, body, indent);
        for (var index = 0; index < parts.Count; index++)
        {
            // A single part and the first condition stay behind the name of the clause.
            var isBehind = parts.Count == 1 || (isCondition && index == 0);
            if (!isBehind)
            {
                Break(indent + Step);
            }

            WriteTokens(parts[index], index + 1 < parts.Count ? parts[index + 1] : end, isBehind ? indent : indent + Step);
        }
    }

    /// <summary>Writes tokens behind each other. Parentheses and CASE that are too long get their own lines.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <param name="indent">Spaces before the lines that follow.</param>
    private void WriteTokens(int start, int end, int indent)
    {
        if (start >= end || TryWriteFlat(start, end, indent))
        {
            return;
        }

        var index = start;
        while (index < end)
        {
            index = WriteNext(index, end, indent);
        }
    }

    /// <summary>Writes a token, or everything in the parentheses or CASE that it opens.</summary>
    /// <param name="index">Token.</param>
    /// <param name="end">Token after the last one that can be written.</param>
    /// <param name="indent">Spaces before the lines that follow.</param>
    /// <returns>Token after the written ones.</returns>
    private int WriteNext(int index, int end, int indent)
    {
        var close = _clauses.Close(index);
        if (close < 0 || close >= end)
        {
            Separate(index, indent);
            Write(tokens[index].In(sql));
            return index + 1;
        }

        if (!TryWriteFlat(index, close + 1, indent))
        {
            WriteGroup(index, close, indent);
        }

        return close + 1;
    }

    /// <summary>Writes parentheses or CASE over several lines.</summary>
    /// <param name="start">Opening token.</param>
    /// <param name="close">Closing token.</param>
    /// <param name="indent">Spaces before the closing token.</param>
    private void WriteGroup(int start, int close, int indent)
    {
        Separate(start, indent);
        Write(tokens[start].In(sql));
        if (_clauses.IsQuery(start))
        {
            Break(indent + Step);
            WriteQuery(start + 1, close, indent + Step);
        }
        else if (_clauses.Is(start, "("))
        {
            WriteList(start + 1, close, indent + Step);
        }
        else
        {
            WriteCase(start + 1, close, indent + Step);
        }

        Break(indent);
        Write(tokens[close].In(sql));
    }

    /// <summary>Writes the parts between commas. Short values fill the lines, and others get their own.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <param name="indent">Spaces before each line.</param>
    private void WriteList(int start, int end, int indent)
    {
        var parts = _clauses.DivideList(start, end);
        var isSimple = end - start <= parts.Count + parts.Count;
        for (var index = 0; index < parts.Count; index++)
        {
            var next = index + 1 < parts.Count ? parts[index + 1] : end;
            if (index == 0 || !isSimple || _result.Length - _line + tokens[next - 1].End - tokens[parts[index]].Start >= Width)
            {
                Break(indent);
            }

            WriteTokens(parts[index], next, indent);
        }
    }

    /// <summary>Writes the content of CASE with a line for each condition.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token END.</param>
    /// <param name="indent">Spaces before each line.</param>
    private void WriteCase(int start, int end, int indent)
    {
        var first = start;
        var index = start;
        while (index < end)
        {
            var isBranch = _clauses.Is(index, "WHEN") || _clauses.Is(index, "ELSE");
            if (isBranch)
            {
                WriteTokens(first, index, indent);
                Break(indent);
                first = index;
            }

            index = Math.Max(index, _clauses.Close(index)) + 1;
        }

        WriteTokens(first, end, indent);
    }

    /// <summary>Writes tokens in the present line when they fit.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <param name="indent">Spaces before a line that must start first.</param>
    /// <returns>Whether they were written.</returns>
    private bool TryWriteFlat(int start, int end, int indent)
    {
        Separate(start, indent);
        var room = Width - (_result.Length - _line);
        if (tokens[end - 1].End - tokens[start].Start > room + room)
        {
            return false;
        }

        var text = new StringBuilder();
        for (var index = start; index < end; index++)
        {
            var token = tokens[index].In(sql);
            if (index > start && NeedsSpace(index))
            {
                _ = text.Append(' ');
            }

            _ = text.Append(token);
            room = _clauses.IsQuery(index) ? Math.Min(room, QueryWidth) : room;
            if (text.Length > room || EndsLine(index, end))
            {
                return false;
            }
        }

        Write(text.ToString());
        return true;
    }

    /// <summary>Starts a line.</summary>
    /// <param name="indent">Spaces before its text.</param>
    private void Break(int indent)
    {
        _ = _result.Append(CodeText.Break);
        _line = _result.Length;
        _ = _result.Append(' ', indent);
        _isFresh = true;
    }

    /// <summary>Writes a text.</summary>
    /// <param name="text">Text.</param>
    private void Write(ReadOnlySpan<char> text)
    {
        _ = _result.Append(text);
        _isFresh = false;
    }

    /// <summary>Writes the space before a token, or a line break after a comment that needs one.</summary>
    /// <param name="index">Token.</param>
    /// <param name="indent">Spaces before a new line.</param>
    private void Separate(int index, int indent)
    {
        if (_isFresh)
        {
            return;
        }

        if (NeedsBreak(index))
        {
            Break(indent);
        }
        else if (NeedsSpace(index) && _result[^1] is not ' ')
        {
            _ = _result.Append(' ');
        }
    }

    /// <summary>Reports whether a token is a comment that ends with its line.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Whether nothing can follow it in the same line.</returns>
    private bool IsLineComment(int index) => tokens[index].Kind is CodeTokenKind.Comment && sql[tokens[index].Start] is not '/';

    /// <summary>Reports whether a token cannot be followed by the next one in the same line.</summary>
    /// <param name="index">Token.</param>
    /// <param name="end">Token after the last one of the line.</param>
    /// <returns>Whether the line must end, or already contains several lines.</returns>
    private bool EndsLine(int index, int end) => IsLineComment(index) || tokens[index].In(sql).Contains(CodeText.Break) || (index + 1 < end && NeedsBreak(index + 1));

    /// <summary>Reports whether a token must start a line: after a comment, and for quoted texts that are joined because a line break divides them.</summary>
    /// <param name="index">Token after the first one.</param>
    /// <returns>Whether a line break is needed.</returns>
    private bool NeedsBreak(int index) =>
        IsLineComment(index - 1) || (tokens[index].Kind is CodeTokenKind.Text && tokens[index - 1].Kind is CodeTokenKind.Text && _clauses.StartsLine(index));

    /// <summary>Reports whether a space stands before a token.</summary>
    /// <param name="index">Token after the first one.</param>
    /// <returns>Whether a space is needed.</returns>
    private bool NeedsSpace(int index)
    {
        if (_clauses.Is(index, ",") || _clauses.Is(index, ";") || _clauses.Is(index, ")") || _clauses.Is(index - 1, "("))
        {
            return false;
        }

        // Words that were written together, such as the name of a function and its parenthesis, stay together.
        var isApart = tokens[index - 1].End < tokens[index].Start;
        return isApart || _clauses.Is(index - 1, ",") || IsComparison(index) != IsComparison(index - 1);
    }

    /// <summary>Reports whether a token belongs to a comparison such as = or &lt;&gt;. Other operators can contain the same symbols.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Whether it is a part of one.</returns>
    private bool IsComparison(int index)
    {
        if (!IsOperator(index))
        {
            return false;
        }

        var (first, last) = (index, index);
        while (first > 0 && tokens[first - 1].End == tokens[first].Start && IsOperator(first - 1))
        {
            first--;
        }

        while (last + 1 < tokens.Count && tokens[last].End == tokens[last + 1].Start && IsOperator(last + 1))
        {
            last++;
        }

        return !sql.AsSpan(tokens[first].Start, tokens[last].End - tokens[first].Start).ContainsAnyExcept(Comparisons);
    }

    /// <summary>Reports whether a token is a part of an operator.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Whether it is one.</returns>
    private bool IsOperator(int index) => tokens[index].Kind is CodeTokenKind.Symbol && !Marks.Contains(sql[tokens[index].Start]);
}
