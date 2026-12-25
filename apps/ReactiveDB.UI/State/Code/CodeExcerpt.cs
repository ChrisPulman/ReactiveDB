// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>The statement at a place of a text, read without the rest of the text.</summary>
/// <param name="Start">Place of its first character.</param>
/// <param name="Text">Statement.</param>
/// <param name="Offset">Place in the statement at which help is needed.</param>
/// <param name="Tokens">Tokens of the statement without comments.</param>
/// <param name="IsCode">Whether the place is outside of quoted text and comments.</param>
internal sealed record CodeExcerpt(CodePosition Start, string Text, int Offset, List<CodeToken> Tokens, bool IsCode)
{
    /// <summary>Most lines before the place that are read.</summary>
    private const int LinesBefore = 400;

    /// <summary>Most lines after the place that are read.</summary>
    private const int LinesAfter = 200;

    /// <summary>Reads the statement at a place.</summary>
    /// <param name="text">Text.</param>
    /// <param name="states">States of its lines.</param>
    /// <param name="syntax">Language.</param>
    /// <param name="place">Place.</param>
    /// <returns>The statement, which can be empty.</returns>
    internal static CodeExcerpt Read(CodeText text, CodeStates states, CodeSyntax syntax, CodePosition place)
    {
        var first = Math.Max(0, place.Line - LinesBefore);
        var last = Math.Min(text.Count - 1, place.Line + LinesAfter);
        var part = text.Slice(new(first, 0), new(last, text[last].Length));
        var offset = text.Offset(place) - text.Offset(first);
        var tokens = new List<CodeToken>();
        var (start, end, isCode) = (0, part.Length, true);
        var scanner = new CodeScanner(syntax, part, states.Start(first));
        while (scanner.MoveNext())
        {
            var token = scanner.Current;
            isCode &= !IsInside(token, part, offset);
            if (token.Is(part, ";"))
            {
                if (token.End > offset)
                {
                    end = token.Start;
                    break;
                }

                start = token.End;
                tokens.Clear();
            }
            else
            {
                Add(tokens, token, part, syntax);
            }
        }

        var moved = start;
        return new(text.Position(text.Offset(first) + start), part[start..end], offset - start, tokens.ConvertAll(token => token with { Start = token.Start - moved }), isCode);
    }

    /// <summary>Adds a token that is not a comment.</summary>
    /// <param name="tokens">Destination.</param>
    /// <param name="token">Token.</param>
    /// <param name="text">Text.</param>
    /// <param name="syntax">Language.</param>
    private static void Add(List<CodeToken> tokens, CodeToken token, string text, CodeSyntax syntax)
    {
        if (token.Kind is CodeTokenKind.Comment)
        {
            return;
        }

        // A word after a dot is a name, but the name after this dot can still be missing.
        var isApart = token.Kind is CodeTokenKind.Word && tokens is [.., var before] && before.Is(text, ".") && before.End < token.Start;
        tokens.Add(isApart ? token with { Kind = syntax.Words.Classify(token.In(text)) } : token);
    }

    /// <summary>Reports whether a place is inside of a comment or quoted text.</summary>
    /// <param name="token">Token.</param>
    /// <param name="text">Text.</param>
    /// <param name="offset">Place.</param>
    /// <returns>Whether letters at the place belong to the token.</returns>
    private static bool IsInside(CodeToken token, string text, int offset)
    {
        if (token.Kind is not (CodeTokenKind.Comment or CodeTokenKind.Text) || offset <= token.Start || offset > token.End)
        {
            return false;
        }

        var written = token.In(text);
        var isClosed = written.Length > 1 && (written[^1] is '\'' or '/' || (written[0] is '$' && written[^1] is '$'));
        return offset < token.End || !isClosed;
    }
}
