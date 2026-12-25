// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Counts nested blocks, whose semicolons do not end the statement around them.</summary>
/// <param name="language">Language.</param>
/// <param name="tokens">Tokens of the script.</param>
/// <param name="text">Script.</param>
internal sealed class CodeBlocks(CodeLanguage language, List<CodeToken> tokens, string text)
{
    /// <summary>Word that ends a block.</summary>
    private const string EndWord = "END";

    /// <summary>Words that start a block in MySQL routines.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Loops = NativeWords.Lookup("IF", "LOOP", "WHILE", "REPEAT");

    /// <summary>Words after BEGIN that start a transaction instead of a block.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Transactions = NativeWords.Lookup("TRAN", "TRANSACTION", "DISTRIBUTED", ";");

    /// <summary>Words after IF that belong to a condition of a definition.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Existence = NativeWords.Lookup("EXISTS", "NOT");

    /// <summary>Gets a value indicating whether the statement can contain blocks.</summary>
    internal bool IsCounting { get; init; }

    /// <summary>Gets the number of open blocks.</summary>
    internal int Depth { get; private set; }

    /// <summary>Reports whether only blanks come before a token in its line.</summary>
    /// <param name="token">Token.</param>
    /// <param name="text">Script.</param>
    /// <returns>Whether it is the first one.</returns>
    internal static bool StartsLine(CodeToken token, string text)
    {
        var before = text.AsSpan(0, token.Start);
        return before[(before.LastIndexOf('\n') + 1)..].IsWhiteSpace();
    }

    /// <summary>Counts a token.</summary>
    /// <param name="index">Token.</param>
    internal void Read(int index)
    {
        var token = tokens[index];
        if (!IsCounting)
        {
            return;
        }

        if (token.Is(text, EndWord))
        {
            Depth = Math.Max(0, Depth - 1);
            return;
        }

        // The second word of END IF and END LOOP was counted with the first one.
        var isRest = index > 0 && tokens[index - 1].Is(text, EndWord);
        if (!isRest && Starts(token, index + 1 < tokens.Count ? tokens[index + 1].In(text) : default))
        {
            Depth++;
        }
    }

    /// <summary>Reports whether a block starts.</summary>
    /// <param name="token">Word.</param>
    /// <param name="next">Following token.</param>
    /// <returns>Whether it needs its own END.</returns>
    private bool Starts(CodeToken token, ReadOnlySpan<char> next)
    {
        var isBlock = token.Is(text, "CASE") || (token.Is(text, "BEGIN") && !Transactions.Contains(next));
        return isBlock || (language is CodeLanguage.MySql && Loops.Contains(token.In(text)) && IsControl(token, next));
    }

    /// <summary>Distinguishes a control statement from a function or a condition with the same word.</summary>
    /// <param name="token">Word.</param>
    /// <param name="next">Following token.</param>
    /// <returns>Whether a block starts.</returns>
    private bool IsControl(CodeToken token, ReadOnlySpan<char> next) =>
        next is "(" ? !token.Is(text, "REPEAT") && StartsLine(token, text) : !token.Is(text, "IF") || !Existence.Contains(next);
}
