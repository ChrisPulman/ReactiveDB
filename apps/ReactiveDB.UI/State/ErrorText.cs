// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State;

/// <summary>Turns failures into messages that say what the user can do.</summary>
internal static class ErrorText
{
    /// <summary>Text before the line number in messages of MySQL.</summary>
    private const string MySqlLine = " at line ";

    /// <summary>Start of a hint of PostgreSQL that names a similar table or column.</summary>
    private const string ServerSuggestion = "Perhaps";

    /// <summary>Text before the name of a parameter that belongs to this application, not to the user.</summary>
    private const string ParameterSuffix = " (Parameter '";

    /// <summary>Prefix of messages about files.</summary>
    private const string FilePrefix = "InterchangeUnsupported: ";

    /// <summary>Error codes of a full disk on Windows and Unix.</summary>
    private static readonly int[] DiskFull = [unchecked((int)0x80070070), 28];

    /// <summary>Characters that end a word.</summary>
    private static readonly SearchValues<char> WordEnds = SearchValues.Create(" \r\n\t(;,");

    /// <summary>Words that follow a table name, used to correct a misspelled one.</summary>
    private static readonly string[] Keywords =
    [
        "SELECT", "FROM", "WHERE", "GROUP", "HAVING", "ORDER", "LIMIT", "OFFSET", "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "UNION", "INTERSECT", "EXCEPT",
        "INSERT", "INTO", "VALUES", "UPDATE", "DELETE", "CREATE", "TABLE", "VIEW", "INDEX", "ALTER", "DROP", "WINDOW", "QUALIFY", "RETURNING",
    ];

    /// <summary>Selects a message for a failure.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="names">Known tables and columns that can replace a misspelled name, or null.</param>
    /// <returns>One readable message.</returns>
    internal static string For(Exception error, IReadOnlyList<string>? names = null)
    {
        var details = Describe(error, null, names);
        return details.Hint is null ? details.Message : $"{details.Message} {details.Hint}";
    }

    /// <summary>Gets the text of the source without any change.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Messages of the failure and its causes, one in each line.</returns>
    internal static string Original(Exception error)
    {
        var lines = new List<string>();
        for (var current = Unwrap(error); current is not null; current = current.InnerException)
        {
            if (!lines.Contains(current.Message))
            {
                lines.Add(current.Message);
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Explains a failure and finds its place in a script.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="sql">Script, or null when no script was involved.</param>
    /// <param name="names">Known tables and columns that can replace a misspelled name, or null.</param>
    /// <returns>The explanation.</returns>
    internal static ErrorDetails Describe(Exception error, string? sql, IReadOnlyList<string>? names = null)
    {
        var cause = Unwrap(error);
        var original = Original(error);
        if (Known(cause) is var (message, hint))
        {
            return new(message, hint, original);
        }

        var facts = Read(cause);
        foreach (var rule in facts.Rules)
        {
            if (rule.Matches(facts.Code, facts.Text, out var name))
            {
                return Explain(rule, name, facts, original, sql, names);
            }
        }

        var place = sql is null ? (-1, 0) : ErrorPlace.Find(sql, string.Empty, facts);
        return new(Clean(facts.Text), facts.Hint, original, place.Item1, place.Item2);
    }

    /// <summary>Applies the advice for a known message.</summary>
    /// <param name="rule">Advice.</param>
    /// <param name="name">Name in the message.</param>
    /// <param name="facts">Facts of the failure.</param>
    /// <param name="original">Text of the source.</param>
    /// <param name="sql">Script, or null.</param>
    /// <param name="names">Known names, or null.</param>
    /// <returns>The explanation.</returns>
    private static ErrorDetails Explain(ErrorRule rule, string name, in ErrorFacts facts, string original, string? sql, IReadOnlyList<string>? names)
    {
        var nearest = rule.Kind switch
        {
            NameKind.Object when names is not null => NearestName.Find(name[(name.LastIndexOf('.') + 1)..], names),
            NameKind.Keyword => NearestName.Find(FirstWord(name), Keywords),
            _ => null,
        };
        var hint = nearest is null ? Advice(rule, facts) : $"Did you mean {nearest}?";
        var place = sql is null ? (-1, 0) : Place(rule.Kind, name, sql, facts);
        return new(ErrorRule.Fill(rule.Message, Shorten(name)), hint is null ? null : ErrorRule.Fill(hint, name), original, place.Item1, place.Item2)
        {
            CanSuggest = names is null && rule.Kind is NameKind.Object,
        };
    }

    /// <summary>Finds the place of a mistake.</summary>
    /// <param name="kind">What the name stands for.</param>
    /// <param name="name">Name in the message.</param>
    /// <param name="sql">Script.</param>
    /// <param name="facts">Facts of the failure.</param>
    /// <returns>Position and length, or -1.</returns>
    private static (int Position, int Length) Place(NameKind kind, string name, string sql, in ErrorFacts facts)
    {
        // The name of a table or column can contain spaces.
        var whole = kind is NameKind.Object ? ErrorPlace.Find(sql, name, facts) : (-1, 0);
        return whole is (< 0, _) ? ErrorPlace.Find(sql, kind is NameKind.None ? string.Empty : FirstWord(name), facts) : whole;
    }

    /// <summary>Selects the advice of the application, unless the server suggests a name.</summary>
    /// <param name="rule">Advice of the application.</param>
    /// <param name="facts">Facts with the advice of the server.</param>
    /// <returns>The advice, or null.</returns>
    private static string? Advice(ErrorRule rule, in ErrorFacts facts) =>
        rule.Hint is null || facts.Hint?.StartsWith(ServerSuggestion, StringComparison.Ordinal) is true ? facts.Hint : rule.Hint;

    /// <summary>Selects the failure that says most.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>The failure or its cause.</returns>
    private static Exception Unwrap(Exception error) => error is AggregateException { InnerExceptions: [var single] } ? Unwrap(single) : error;

    /// <summary>Explains failures that are recognized by their type.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Message and advice, or null.</returns>
    private static (string Message, string? Hint)? Known(Exception error) => error switch
    {
        OperationCanceledException => ("Canceled.", null),

        // The cause must not hide that a command may have been executed.
        UncertainCommandException => (error.Message, null),
        ObjectDisposedException => ("This result was closed or replaced by a newer one.", "Run the query again."),
        IOException when error.Message.Contains(".lock", StringComparison.Ordinal) =>
            ("This database is already open here or in another program.", "Close it first, then try again."),
        IOException when Array.IndexOf(DiskFull, error.HResult) >= 0 => ("The disk is full.", "Free some space, then try again."),
        UnauthorizedAccessException when !error.Message.StartsWith("Link", StringComparison.Ordinal) && !error.Message.Contains("links", StringComparison.Ordinal) =>
            ($"Access was denied. {Clean(error.Message)}", null),
        _ => Remote(error),
    };

    /// <summary>Explains failures to reach a server.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Message and advice, or null.</returns>
    private static (string Message, string? Hint)? Remote(Exception error) => error switch
    {
        PostgresException => null,

        // Database links say themselves which side was refused and what to do. Drivers wrap the failure of the secure connection.
        AuthenticationException => Split(error.Message),
        SqlException { InnerException: AuthenticationException } =>
            ("This computer does not trust the certificate of the server.",
                "SQL Server writes its own certificate when none is installed. If you trust the network, choose \"Encrypted, but the certificate is not checked\" under the other settings."),
        { InnerException: AuthenticationException } =>
            ("The secure connection was refused.", "Check that the certificate is valid and names this server. For a private certificate, choose the file of its certificate authority."),
        SocketException or { InnerException: SocketException } =>
            ("The server cannot be reached.", "Check the address and port, that the server is running and that no firewall blocks it."),
        NpgsqlException { InnerException: IOException } => ("The connection was lost.", "Check that the server is running, then try again."),
        TimeoutException or { InnerException: TimeoutException } => ("The source did not answer in time.", "Limit the rows, or try again when it is less busy."),
        OutOfMemoryException when !error.Message.StartsWith("Cannot allocate a buffer", StringComparison.Ordinal) =>
            ("There is not enough memory.", "Close other results, or limit the rows."),
        _ => null,
    };

    /// <summary>Separates the first sentence of a message from the advice after it.</summary>
    /// <param name="message">Message.</param>
    /// <returns>Message and advice, or null.</returns>
    private static (string Message, string? Hint) Split(string message)
    {
        const string separator = ". ";
        var end = message.IndexOf(separator, StringComparison.Ordinal);
        return end < 0 ? (message, null) : (message[..(end + 1)], message[(end + separator.Length)..]);
    }

    /// <summary>Reads the code and position of a provider failure.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Facts for the advice.</returns>
    private static ErrorFacts Read(Exception error) => error switch
    {
        PostgresException server => new(PostgreSqlErrors.Rules, server.MessageText, server.SqlState, server.Hint, server.Position),
        MySqlException server => new(MySqlErrors.Rules, server.Message, Code(server.Number), Line: MySqlLineOf(server.Message)),
        SqlException server => new(SqlServerErrors.Rules, server.Message, Code(server.Number), Line: server.LineNumber),
        SqliteException file => new(SqliteErrors.Rules, file.Message, Code(file.SqliteErrorCode)),
        _ => new(EngineErrors.Rules, error.Message),
    };

    /// <summary>Formats a provider code.</summary>
    /// <param name="number">Code.</param>
    /// <returns>Invariant text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Code(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads the line number that MySQL writes into its messages.</summary>
    /// <param name="message">Message.</param>
    /// <returns>One-based line, or zero.</returns>
    private static int MySqlLineOf(string message)
    {
        var start = message.LastIndexOf(MySqlLine, StringComparison.Ordinal);
        return start >= 0 && int.TryParse(message.AsSpan(start + MySqlLine.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var line) ? line : 0;
    }

    /// <summary>Removes parts of a message that only concern programmers.</summary>
    /// <param name="message">Original message.</param>
    /// <returns>The remaining text.</returns>
    private static string Clean(string message)
    {
        var suffix = message.IndexOf(ParameterSuffix, StringComparison.Ordinal);
        var text = (suffix < 0 ? message : message[..suffix]).Trim();
        return text.StartsWith(FilePrefix, StringComparison.Ordinal) ? text[FilePrefix.Length..] : text;
    }

    /// <summary>Gets the first word of a quoted part of a statement.</summary>
    /// <param name="text">Quoted text.</param>
    /// <returns>Text before the first space or line break.</returns>
    private static string FirstWord(string text)
    {
        var end = text.AsSpan().IndexOfAny(WordEnds);
        return end <= 0 ? text : text[..end];
    }

    /// <summary>Shortens the rest of a statement that a server quotes.</summary>
    /// <param name="name">Name or statement.</param>
    /// <returns>One line.</returns>
    private static string Shorten(string name)
    {
        const int maximum = 60;
        var end = name.AsSpan().IndexOfAny('\r', '\n');
        var line = end < 0 ? name : name[..end];
        return line.Length > maximum ? $"{line[..maximum]}…" : line;
    }
}
