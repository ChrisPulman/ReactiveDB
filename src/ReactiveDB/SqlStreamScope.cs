// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Distinguishes physical stream sources from scoped SQL relations.</summary>
internal static class SqlStreamScope
{
    /// <summary>Scope outside all parentheses.</summary>
    private const int RootScope = -1;

    /// <summary>Finds physical source positions.</summary>
    /// <param name="normalized">Comment-free SQL.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <returns>Offsets into the normalized query.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static HashSet<int> Sources(string normalized, MatchCollection tokens) => Sources(tokens, Locals(normalized, tokens));

    /// <summary>Finds scoped local relation visibility positions.</summary>
    /// <param name="normalized">Comment-free SQL.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <returns>Local relation visibility positions.</returns>
    private static Dictionary<(int Scope, string Name), int> Locals(string normalized, MatchCollection tokens)
    {
        var locals = new Dictionary<(int Scope, string Name), int>();
        var pendingLocals = new Dictionary<int, (int Scope, string Name)>();
        var recursiveScopes = new HashSet<int>();
        var scopes = new Stack<int>();
        scopes.Push(RootScope);
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index].Value;
            if (Recursive(tokens, index))
            {
                _ = recursiveScopes.Add(scopes.Peek());
            }

            if (token == "(")
            {
                scopes.Push(index);
            }
            else if (token == ")" && scopes.Count > 1)
            {
                if (pendingLocals.Remove(tokens[scopes.Pop()].Index, out var local))
                {
                    locals[local] = tokens[index].Index;
                }
            }
            else if (HeaderCandidate(tokens, index))
            {
                Declare(normalized, tokens[index], scopes.Peek(), recursiveScopes, locals, pendingLocals);
            }
        }

        return locals;
    }

    /// <summary>Registers a local relation header in its declaring scope.</summary>
    /// <param name="normalized">Comment-free SQL.</param>
    /// <param name="token">Candidate name token.</param>
    /// <param name="scope">Declaring scope.</param>
    /// <param name="recursiveScopes">Scopes permitting recursive references.</param>
    /// <param name="locals">Registered visibility positions.</param>
    /// <param name="pendingLocals">Definitions waiting for their closing delimiter.</param>
    private static void Declare(
        string normalized,
        Match token,
        int scope,
        HashSet<int> recursiveScopes,
        Dictionary<(int Scope, string Name), int> locals,
        Dictionary<int, (int Scope, string Name)> pendingLocals)
    {
        var header = SqlNesting.Header.Match(normalized[token.Index..]);
        if (!header.Success)
        {
            return;
        }

        var local = (scope, header.Groups["name"].Value.ToUpperInvariant());
        locals[local] = RootScope;
        if (recursiveScopes.Contains(scope))
        {
            return;
        }

        locals[local] = int.MaxValue;
        pendingLocals.Add(token.Index + header.Length - 1, local);
    }

    /// <summary>Finds physical source token positions.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="locals">Scoped local relation positions.</param>
    /// <returns>Unbound physical source positions.</returns>
    private static HashSet<int> Sources(MatchCollection tokens, Dictionary<(int Scope, string Name), int> locals)
    {
        var sources = new HashSet<int>();
        var scopes = new Stack<int>();
        scopes.Push(RootScope);
        var contexts = new Stack<bool>();
        var queryContext = true;
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            var token = tokens[index].Value;
            if (token == "(")
            {
                contexts.Push(queryContext);
                scopes.Push(index);
                queryContext = tokens[index + 1].Value.Equals("FROM", StringComparison.OrdinalIgnoreCase);
            }
            else if (token == ")" && contexts.Count != 0)
            {
                queryContext = contexts.Pop();
                _ = scopes.Pop();
            }
            else if (token.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                queryContext = true;
            }

            if (!queryContext || !SourceKeyword(tokens, index))
            {
                continue;
            }

            var next = tokens[index + 1];
            if (next.Value != "(" && !LocalVisible(scopes, locals, next))
            {
                _ = sources.Add(next.Index);
            }
        }

        return sources;
    }

    /// <summary>Recognizes source clause keywords.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether a source follows.</returns>
    private static bool SourceKeyword(MatchCollection tokens, int index) =>
        tokens[index].Value.Equals("JOIN", StringComparison.OrdinalIgnoreCase)
        || (tokens[index].Value.Equals("FROM", StringComparison.OrdinalIgnoreCase)
            && (index == 0 || !tokens[index - 1].Value.Equals("DISTINCT", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Recognizes a recursive scope modifier.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether a recursive scope starts here.</returns>
    private static bool Recursive(MatchCollection tokens, int index) =>
        tokens[index].Value.Equals("RECURSIVE", StringComparison.OrdinalIgnoreCase)
        && index > 0 && tokens[index - 1].Value.Equals("WITH", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes positions that can introduce local relation headers.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether to parse a header.</returns>
    private static bool HeaderCandidate(MatchCollection tokens, int index) =>
        index > 0 && (tokens[index - 1].Value.Equals("WITH", StringComparison.OrdinalIgnoreCase)
        || tokens[index - 1].Value.Equals("RECURSIVE", StringComparison.OrdinalIgnoreCase) || tokens[index - 1].Value == ",");

    /// <summary>Checks relation visibility in enclosing scopes.</summary>
    /// <param name="scopes">Enclosing scopes.</param>
    /// <param name="locals">Local relation visibility positions.</param>
    /// <param name="next">Source token.</param>
    /// <returns>Whether a local relation resolves this source.</returns>
    private static bool LocalVisible(Stack<int> scopes, Dictionary<(int Scope, string Name), int> locals, Match next)
    {
        foreach (var scope in scopes)
        {
            if (locals.TryGetValue((scope, next.Value.ToUpperInvariant()), out var visible) && next.Index > visible)
            {
                return true;
            }
        }

        return false;
    }
}
