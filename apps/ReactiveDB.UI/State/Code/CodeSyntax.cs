// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Quoting, comments, parameters and words of one language.</summary>
internal sealed class CodeSyntax
{
    /// <summary>Text without any structure.</summary>
    internal static readonly CodeSyntax Plain = new(CodeLanguage.Plain, string.Empty);

    /// <summary>SQL of ReactiveDB.</summary>
    internal static readonly CodeSyntax Native = new(CodeLanguage.Native, "$?@:") { HasNestedComments = true, HasEscapeStrings = true, HasDollarQuotes = true };

    /// <summary>SQL of SQLite.</summary>
    internal static readonly CodeSyntax Sqlite = new(CodeLanguage.Sqlite, "@:$?") { HasBackticks = true, HasBrackets = true };

    /// <summary>SQL of PostgreSQL.</summary>
    internal static readonly CodeSyntax PostgreSql = new(CodeLanguage.PostgreSql, "@:$?") { HasNestedComments = true, HasEscapeStrings = true, HasDollarQuotes = true, WordSymbols = "$" };

    /// <summary>SQL of MySQL and MariaDB.</summary>
    internal static readonly CodeSyntax MySql = new(CodeLanguage.MySql, "@?:") { HasBackticks = true, HasBackslashes = true, HasHashComments = true, WordSymbols = "$" };

    /// <summary>SQL of SQL Server.</summary>
    internal static readonly CodeSyntax SqlServer = new(CodeLanguage.SqlServer, "@?:") { HasNestedComments = true, HasBrackets = true, WordSymbols = "$#@" };

    /// <summary>Characters that start a parameter.</summary>
    private readonly SearchValues<char> _marks;

    /// <summary>Initializes a new instance of the <see cref="CodeSyntax"/> class.</summary>
    /// <param name="language">Language.</param>
    /// <param name="marks">Characters that start a parameter.</param>
    private CodeSyntax(CodeLanguage language, string marks)
    {
        Language = language;
        _marks = SearchValues.Create(marks);
        Words = CodeWords.For(language);
    }

    /// <summary>Gets the language.</summary>
    internal CodeLanguage Language { get; }

    /// <summary>Gets the words of the language.</summary>
    internal CodeWords Words { get; }

    /// <summary>Gets a value indicating whether comments can contain comments.</summary>
    internal bool HasNestedComments { get; private init; }

    /// <summary>Gets a value indicating whether text after the letter E can contain backslashes that change the next character.</summary>
    internal bool HasEscapeStrings { get; private init; }

    /// <summary>Gets a value indicating whether every text can contain such backslashes and double quotes mark text.</summary>
    internal bool HasBackslashes { get; private init; }

    /// <summary>Gets a value indicating whether text can stand between dollar signs.</summary>
    internal bool HasDollarQuotes { get; private init; }

    /// <summary>Gets a value indicating whether a number sign starts a comment.</summary>
    internal bool HasHashComments { get; private init; }

    /// <summary>Gets a value indicating whether names can stand between backticks.</summary>
    internal bool HasBackticks { get; private init; }

    /// <summary>Gets a value indicating whether names can stand between square brackets.</summary>
    internal bool HasBrackets { get; private init; }

    /// <summary>Gets the characters other than letters, digits and the underscore that can be inside of names.</summary>
    internal string WordSymbols { get; private init; } = string.Empty;

    /// <summary>Selects the language of an editor.</summary>
    /// <param name="session">Source of the editor.</param>
    /// <returns>The language of its scripts.</returns>
    internal static CodeSyntax For(IDataSession session)
    {
        if (session is LinkSession)
        {
            return Plain;
        }

        (ISqlDialect Dialect, CodeSyntax Syntax)[] servers =
        [
            (SqlDialects.Sqlite, Sqlite),
            (SqlDialects.PostgreSql, PostgreSql),
            (SqlDialects.MySql, MySql),
            (SqlDialects.SqlServer, SqlServer),
        ];
        return Array.Find(servers, server => ReferenceEquals(server.Dialect, session.Dialect)).Syntax ?? Native;
    }

    /// <summary>Reports whether a character starts a parameter when a name or number follows.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether it is a parameter mark.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsMark(char character) => _marks.Contains(character);

    /// <summary>Reports whether a character belongs to a name that already started.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether the name continues.</returns>
    internal bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '_' || WordSymbols.Contains(character);
}
