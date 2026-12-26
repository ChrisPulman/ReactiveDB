// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Tests shell command arguments and SQL statement framing.</summary>
public sealed class ShellInputTests
{
    /// <summary>Command arguments preserve quoted whitespace, doubled quotes and literal backslashes.</summary>
    /// <param name="line">A complete command line.</param>
    /// <param name="expected">Arguments joined with a vertical bar.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", "")]
    [Arguments(" \t ", "")]
    [Arguments("one", "one")]
    [Arguments(" one  two\tthree ", "one|two|three")]
    [Arguments("'' \"\"", "|")]
    [Arguments("pre' a 'post \"b c\"", "pre a post|b c")]
    [Arguments("'a''b' \"c\"\"d\"", "a'b|c\"d")]
    [Arguments("'a\"b' \"c'd\" C:\\data\\file", "a\"b|c'd|C:\\data\\file")]
    public async Task Tokenize_DecodesArguments(string line, string expected)
    {
        var arguments = ShellInput.Tokenize(line);
        await Assert.That(string.Join('|', arguments)).IsEqualTo(expected);
    }

    /// <summary>An empty quoted argument is distinct from no argument.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Tokenize_EmptyQuotedArgument_IsRetained()
    {
        var arguments = ShellInput.Tokenize("''");
        await Assert.That(arguments.Count).IsEqualTo(1);
        await Assert.That(arguments[0]).IsEqualTo(string.Empty);
        await Assert.That(ShellInput.Tokenize(" ").Count).IsEqualTo(0);
    }

    /// <summary>An unfinished single or double quoted argument is rejected.</summary>
    /// <param name="line">A command with an unfinished quote.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("'")]
    [Arguments(".print 'unterminated")]
    [Arguments(".print \"unterminated")]
    [Arguments(".print 'escaped''")]
    public async Task Tokenize_UnterminatedQuote_Throws(string line) =>
        await Assert.That(() => ShellInput.Tokenize(line)).Throws<FormatException>();

    /// <summary>Only semicolons outside SQL quotes and comments complete a statement.</summary>
    /// <param name="sql">Buffered SQL, including any incomplete suffix.</param>
    /// <param name="complete">The prefix ending at the last complete statement.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", "")]
    [Arguments("SELECT 1", "")]
    [Arguments("SELECT 1;", "SELECT 1;")]
    [Arguments("SELECT 1; SELECT 2", "SELECT 1;")]
    [Arguments("SELECT 1; SELECT 2; tail", "SELECT 1; SELECT 2;")]
    [Arguments("SELECT ';'", "")]
    [Arguments("SELECT 'a'';b'; next", "SELECT 'a'';b';")]
    [Arguments("SELECT \"a\"\";b\"; next", "SELECT \"a\"\";b\";")]
    [Arguments("SELECT 'unfinished;", "")]
    [Arguments("SELECT \"unfinished;", "")]
    [Arguments("-- ignored;\nSELECT 1; tail", "-- ignored;\nSELECT 1;")]
    [Arguments("SELECT 1; -- unfinished;", "SELECT 1;")]
    [Arguments("/* outer; /* inner; */ outer; */ SELECT 1; tail", "/* outer; /* inner; */ outer; */ SELECT 1;")]
    [Arguments("SELECT 1; /* unfinished;", "SELECT 1;")]
    [Arguments("SELECT 1; /* /x *x /* nested */ tail */ SELECT 2;", "SELECT 1; /* /x *x /* nested */ tail */ SELECT 2;")]
    [Arguments("SELECT 1 - 2 / 3; /", "SELECT 1 - 2 / 3;")]
    [Arguments("SELECT $$;$$; tail", "SELECT $$;$$;")]
    [Arguments("SELECT $tag_1$;$other$;$tag_1$; tail", "SELECT $tag_1$;$other$;$tag_1$;")]
    [Arguments("SELECT $tag$unfinished;", "")]
    [Arguments("SELECT $name; tail", "SELECT $name;")]
    [Arguments("SELECT $name", "")]
    [Arguments("SELECT $; tail", "SELECT $;")]
    public async Task CompleteLength_ReturnsLastStatementBoundary(string sql, string complete) =>
        await Assert.That(ShellInput.CompleteLength(sql)).IsEqualTo(complete.Length);
}
