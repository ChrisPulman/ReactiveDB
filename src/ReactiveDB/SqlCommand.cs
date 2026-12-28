// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages a single SQL write through the database transaction boundary.</summary>
/// <param name="sql">Statement text.</param>
/// <param name="output">Optional destination for projected rows.</param>
internal sealed class SqlCommand(string sql, List<IReadOnlyDictionary<string, object?>>? output = null)
{
    /// <summary>Capture containing the destination name.</summary>
    internal const string TableGroup = "table";

    /// <summary>Quoted literals remain intact when recognizing assignments and predicates.</summary>
    private const string Expression = "(?:[^';]|'(?:[^']|'')*')";

    /// <summary>Writable relation with an optional correlation name.</summary>
    private const string Destination = @"(?<table>\w+)(?:\s+(?:AS\s+)?(?<alias>\w+))??";

    /// <summary>Statements that can project the affected rows.</summary>
    private const string Mutation = Insertion + Changes;

    /// <summary>Start of an insertion up to its target.</summary>
    private const string Insertion = @"(?:INSERT(?:\s+OR\s+(?<conflict>REPLACE|IGNORE))?\s+INTO\s+(?<table>\w+)";

    /// <summary>Insertion input, followed by the other mutations.</summary>
    private const string Changes =
        @"(?:\s*\((?<names>\s*\w+(?:\s*,\s*\w+)*\s*)\)|\s+BY\s+(?<mode>NAME|POSITION))?\s+(?<input>(?<defaultRow>DEFAULT\s+VALUES)|" + Expression + "+?)"
        + @"(?:\s+ON\s+CONFLICT(?:\s*\((?<target>\s*\w+(?:\s*,\s*\w+)*\s*)\))?\s+DO\s+"
        + @"(?:(?<skip>NOTHING)|UPDATE\s+SET\s+(?<change>" + Expression + @"+?)(?:\s+WHERE\s+(?<condition>" + Expression + "+?))?))?"
        + @"|MERGE\s+INTO\s+" + Destination + @"\s+USING\s+(?<merge>" + Expression + "+?)"
        + @"|UPDATE\s+" + Destination + @"\s+SET\s+(?<set>" + Expression + "+?)"
        + @"|DELETE\s+FROM\s+(?:" + Destination + @"(?:\s+USING\s+(?<using>" + Expression + @"+?)|\s+WHERE\s+(?<filter>" + Expression + "+?))"
        + @"|(?<table>\w+)(?:\s+(?:AS\s+)?(?<alias>\w+))?))";

    /// <summary>Shared table and view removal options.</summary>
    private const string DropTarget = @"\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)(?:\s+(?:(?<cascade>CASCADE)|RESTRICT))?";

    /// <summary>Read-only catalog definitions with optional column lists.</summary>
    private const string ViewStatement =
        @"(?<create>CREATE)\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?<view>VIEW)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<table>\w+)"
        + @"(?:\s*\(\s*(?<labels>\w+(?:\s*,\s*\w+)*)\s*\))?(?:\s+SQL\s+SECURITY\s+(?<viewSecurity>DEFINER|INVOKER))?\s+AS\s+(?<query>" + Expression + "+)"
        + @"|(?<drop>DROP)\s+(?<view>VIEW)" + DropTarget
        + @"|ALTER\s+(?<view>VIEW)\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)\s+RENAME\s+TO\s+(?<destination>\w+)";

    /// <summary>Named integer counters.</summary>
    private const string SequenceStatement =
        @"CREATE\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?<sequence>SEQUENCE)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<table>\w+)(?<options>(?:\s+[^;]*)?)"
        + @"|(?<drop>DROP)\s+(?<sequence>SEQUENCE)\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)";

    /// <summary>Standalone indexes over one or more named columns.</summary>
    private const string IndexStatement =
        @"CREATE\s+(?:(?<unique>UNIQUE)\s+)?INDEX\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<index>\w+)\s+ON\s+(?<table>\w+)"
        + @"\s*\(\s*(?<fields>\w+(?:\s*\(\s*\w+\s*\))?(?:\s*,\s*\w+(?:\s*\(\s*\w+\s*\))?)*)\s*\)"
        + @"(?:\s+WHERE\s+(?<guardColumn>\w+)(?:\s+IS\s+(?<guardNot>NOT\s+)?NULL|\s*=\s*(?<guardInteger>[+-]?[0-9]+)))?|DROP\s+INDEX\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<index>\w+)";

    /// <summary>Schema alteration with an isolated action parser.</summary>
    private const string Alteration = @"ALTER\s+TABLE\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)\s+(?<alter>" + Expression + "+?)";

    /// <summary>Statements other than a mutation, and the end of the statement.</summary>
    private const string Definitions = IndexStatement + "|" + Alteration + "|" + ViewStatement + "|" + SequenceStatement
        + @"|TRUNCATE(?:\s+TABLE)?\s+(?<table>\w+)|(?<drop>DROP)\s+TABLE" + DropTarget + @")\s*;?\s*\z";

    /// <summary>Trailing projection.</summary>
    private const string Projection = @")\s+RETURNING\s+(?<output>" + Expression + @"+)\s*;?\s*\z";

    /// <summary>Keep schema captures out of the non-backtracking matcher's per-character mutation state.</summary>
    private static readonly Regex DataChange = new(
        @"\A\s*(?<mutation>" + Mutation + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Single-statement write grammar shared by in-memory and durable transactions.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:" + Definitions,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Require the trailing projection so a source expression cannot consume it.</summary>
    private static readonly Regex Projected = new(
        @"\A\s*(?<mutation>" + Mutation + Projection,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Finds the word after an insertion target. It is an alias when it cannot start the input.</summary>
    private static readonly Regex Inserted = new(
        @"\A\s*INSERT(?:\s+OR\s+(?:REPLACE|IGNORE))?\s+INTO\s+\w+\s+(?<alias>\w+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Words that can follow an insertion target without being its alias.</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> InputWords = System.Collections.Frozen.FrozenSet.ToFrozenSet(
        [
            "AS", "BY", "CALL", "DEFAULT", "DESC", "DESCRIBE", "EXECUTE", "EXPLAIN", "FROM", "PIVOT", "PIVOT_WIDER", "PRAGMA", "SELECT", "SHOW", "SUMMARIZE", "TABLE",
            "UNPIVOT", "VALUES", "WITH",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads an input word without allocating its text.</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> Inputs = InputWords.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>ASCII characters of a word.</summary>
    private static readonly System.Buffers.SearchValues<char> WordCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Statement of the last transaction. It has completed before a caller reads the count.</summary>
    private ValueTask<long> _staged;

    /// <summary>Gets the count from the staged statement.</summary>
    internal ValueTask<long> Affected => _staged;

    /// <summary>Validates the entire command before opening a writable table.</summary>
    /// <param name="text">SQL statement.</param>
    /// <param name="returning">Require a result projection.</param>
    /// <returns>Parsed write.</returns>
    /// <exception cref="FormatException">Unsupported or malformed statement.</exception>
    /// <exception cref="NotSupportedException">A known interchange or attachment statement is not available.</exception>
    internal static Match Parse(string text, bool returning)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = NameAlias(SqlComments.Normalize(text).TrimEnd(), out var named);
        var match = named ? NamedGrammar.Match(text, returning) : Match.Empty;
        if (!match.Success)
        {
            match = (returning ? Projected : DataChange).Match(text);
            if (!match.Success && !returning)
            {
                match = Statement.Match(text);
            }
        }

        SqlNesting.ValidateAliases(match);
        if (text.AsSpan().TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase))
        {
            ValidateDelete(text, match);
        }

        return match.Success ? match : throw SqlInterchangeRejection.Statement(text);
    }

    /// <summary>Rejects a likely clause typo before an unfiltered source can change every row.</summary>
    /// <param name="alias">Potential alias of the mutation source.</param>
    /// <param name="explicitAlias">Optional AS keyword.</param>
    /// <exception cref="FormatException">A bare alias resembles a clause keyword.</exception>
    internal static void ValidateSourceAlias(Group alias, Group explicitAlias)
    {
        const int shortestTypo = 4;
        if (alias.Length >= shortestTypo && !explicitAlias.Success && ResemblesClause(alias.Value.ToUpperInvariant()))
        {
            throw new FormatException($"'{alias.Value}' after the mutation source resembles a clause keyword. Correct the keyword, or write AS before the alias.");
        }
    }

    /// <summary>Runs the command in a database-owned transaction.</summary>
    /// <param name="transaction">Staging catalog.</param>
    /// <param name="token">Cancellation before commit.</param>
    /// <returns>Completion of the statement.</returns>
    internal ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken token)
    {
        var staged = transaction.ExecuteCoreAsync(SqlComments.Blank(sql), output, token);
        if (staged.IsCompletedSuccessfully)
        {
            _staged = staged;
            return default;
        }

        // The task of the statement also completes the transaction callback, so no continuation is necessary to keep its result.
        var pending = staged.AsTask();
        _staged = new(pending);
        return new(pending);
    }

    /// <summary>Rejects a bare alias that is probably a misspelled clause of a DELETE without a condition. As an alias it would remove every row.</summary>
    /// <param name="text">Normalized statement.</param>
    /// <param name="match">Parsed DELETE statement.</param>
    /// <exception cref="FormatException">The alias resembles a clause keyword and does not follow AS.</exception>
    private static void ValidateDelete(string text, Match match)
    {
        if (match.Groups["filter"].Success || match.Groups["using"].Success)
        {
            return;
        }

        var alias = match.Groups["alias"];
        var table = match.Groups[TableGroup];
        if (ResemblesClause(alias.Value.ToUpperInvariant())
            && !text.AsSpan((table.Index + table.Length)..alias.Index).Trim().Equals("AS", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException(
                $"'{alias.Value}' after the DELETE target resembles WHERE, USING or RETURNING. As an alias it would delete every row. Correct the keyword, or write AS before the alias.");
        }
    }

    /// <summary>Checks a potential alias against mutation clause keywords.</summary>
    /// <param name="word">Uppercase word.</param>
    /// <returns>Whether the word has the letters of WHERE or USING, or is within one edit of a clause keyword.</returns>
    private static bool ResemblesClause(string word)
    {
        var letters = word.ToCharArray();
        Array.Sort(letters);
        return letters.AsSpan() is "EEHRW" or "GINSU"
            || SqlEditDistance.Damerau(word, "WHERE") <= 1
            || SqlEditDistance.Damerau(word, "USING") <= 1
            || SqlEditDistance.Damerau(word, "RETURNING") <= 1;
    }

    /// <summary>Writes the optional AS before an insertion alias, so the alias cannot be read as part of the input.</summary>
    /// <param name="text">Normalized statement.</param>
    /// <param name="named">Whether the statement has an insertion alias.</param>
    /// <returns>Statement with an explicit alias, or the same text.</returns>
    private static string NameAlias(string text, out bool named)
    {
        named = false;
        if (!CanName(text))
        {
            return text;
        }

        var alias = Inserted.Match(text).Groups["alias"];
        if (!alias.Success)
        {
            return text;
        }

        var written = alias.Value.Equals("AS", StringComparison.OrdinalIgnoreCase);
        named = written || !InputWords.Contains(alias.Value);
        return named && !written ? text.Insert(alias.Index, "AS ") : text;
    }

    /// <summary>Checks for a possible insertion alias without the grammar. Text outside ASCII always needs the grammar.</summary>
    /// <param name="text">Normalized statement.</param>
    /// <returns>False when the insertion input directly follows its target, or for another statement.</returns>
    private static bool CanName(string text)
    {
        var rest = text.AsSpan().TrimStart();
        const string verb = "INSERT";
        if (!rest.StartsWith(verb, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        rest = rest[verb.Length..];
        var word = Word(ref rest);
        if (word.Equals("OR", StringComparison.OrdinalIgnoreCase))
        {
            _ = Word(ref rest);
            word = Word(ref rest);
        }

        if (!word.Equals("INTO", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        _ = Word(ref rest);
        word = Word(ref rest);
        return (!rest.IsEmpty && !char.IsAscii(rest[0]))
            || (!word.IsEmpty && (word.Equals("AS", StringComparison.OrdinalIgnoreCase) || !Inputs.Contains(word)));
    }

    /// <summary>Reads the next ASCII word.</summary>
    /// <param name="text">Remaining text, advanced past the word.</param>
    /// <returns>The word, or empty text before another character.</returns>
    private static ReadOnlySpan<char> Word(ref ReadOnlySpan<char> text)
    {
        text = text.TrimStart();
        var end = text.IndexOfAnyExcept(WordCharacters);
        var word = end < 0 ? text : text[..end];
        text = text[word.Length..];
        return word;
    }

    /// <summary>Grammars for an insertion with a named target, created on first use. Their captures would slow down every other insertion.</summary>
    private static class NamedGrammar
    {
        /// <summary>Mutation whose insertion target has an alias.</summary>
        private const string Mutations = Insertion + @"\s+AS\s+(?<alias>\w+)" + Changes;

        /// <summary>Statement without a projection.</summary>
        private static readonly Regex Change = new(
            @"\A\s*(?<mutation>" + Mutations + @")\s*;?\s*\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        /// <summary>Statement with a projection.</summary>
        private static readonly Regex Returning = new(
            @"\A\s*(?<mutation>" + Mutations + Projection,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        /// <summary>Parses an insertion with a named target.</summary>
        /// <param name="text">Statement with an explicit alias.</param>
        /// <param name="returning">Whether a projection of changed rows is required.</param>
        /// <returns>Parsed statement, or a failed match when the text after the target is not an alias.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal static Match Match(string text, bool returning) => (returning ? Returning : Change).Match(text);
    }
}
