// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.State.Code.Functions;
using ReactiveDB.UI.Tests.Shell;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Compares the function reference with the functions that the engine really runs, because its catalog does not list all of them.</summary>
public sealed partial class EngineFunctionTests
{
    /// <summary>Prefix that applies an aggregate function to a list.</summary>
    private const string ListPrefix = "LIST_";

    /// <summary>Prefix of the engine for the functions that describe it.</summary>
    private const string EnginePrefix = "REACTIVEDB_";

    /// <summary>A point.</summary>
    private const string Place = "ST_Point(1, 2)";

    /// <summary>A line.</summary>
    private const string Line = "ST_GeomFromText('LINESTRING (0 0, 3 4)')";

    /// <summary>An area.</summary>
    private const string Area = "ST_GeomFromText('POLYGON ((0 0, 4 0, 4 4, 0 0))')";

    /// <summary>Lists that every list function accepts one of.</summary>
    private static readonly string[] Lists = ["[1, 2]", "[1, 2], 1", "[1, 2], [1, 2]", "[true]"];

    /// <summary>Values that show whether a name is a function. Each known function accepts one of them.</summary>
    private static readonly string[] Arguments =
    [
        string.Empty, "1", "1, 2", "1, 2, 3", "'a'", "'a', 'b'", "'5 KB'", "DATE '2024-01-02'", "{'a': 1}", .. Lists,
        Place, $"{Place}, {Place}", Line, $"{Line}, 1", $"{Line}, {Place}", $"{Line}, 0.2, 0.5", $"{Area}, {Place}",
    ];

    /// <summary>Words that return a value and are no functions.</summary>
    private static readonly HashSet<string> Words = new(["TRUE", "FALSE", "NULL", "NOT"], StringComparer.Ordinal);

    /// <summary>Checkpoint procedures are described as calls with an optional database name.</summary>
    /// <param name="name">Procedure name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("checkpoint")]
    [Arguments("force_checkpoint")]
    public async Task CheckpointReferenceDescribesCall(string name)
    {
        await using var session = SourceFactory.CreateMemory(1);
        var functions = await FunctionReader.ReadAsync(session, CancellationToken.None);
        var function = functions.Find(name)!;
        await Assert.That(function.Signatures[0]).Contains("[database]");
        await Assert.That(function.Description).Contains("checkpoint");
        await Assert.That(function.Example).IsEqualTo($"CALL {name}()");
    }

    /// <summary>The reference knows every function whose name occurs in the source text of the engine and that returns a value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReferenceKnowsEveryFunction()
    {
        await using var session = SourceFactory.CreateMemory(1);
        var known = await FunctionReader.ReadAsync(session, CancellationToken.None);
        await using var channel = session.OpenChannel();
        var missing = new List<string>();
        foreach (var name in Names())
        {
            if (known.Find(name) is null && !Words.Contains(name) && await RunsAsync(channel, name))
            {
                missing.Add(name);
            }
        }

        await Assert.That(string.Join(", ", missing)).IsEmpty();
    }

    /// <summary>Functions that are written without parentheses are proposed as such, in the case that the user writes.</summary>
    /// <param name="sql">Written text.</param>
    /// <param name="expected">Text to insert.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("select current_d|", "current_date")]
    [Arguments("SELECT CURRENT_D|", "CURRENT_DATE")]
    [Arguments("SELECT list_ca|", "list_cat(")]
    [Arguments("select localtimes|", "localtimestamp")]
    public async Task WordsNeedNoParentheses(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        var items = await CodeCompletionTests.FindAsync(session, sql);
        await Assert.That(items.FindAll(item => item.Insert.Equals(expected, StringComparison.OrdinalIgnoreCase)).Count).IsEqualTo(1);
        await Assert.That(items[0].Insert).IsEqualTo(expected);
    }

    /// <summary>Collects the names that the engine compares with, and the list forms of its aggregate functions.</summary>
    /// <returns>Names in upper case.</returns>
    private static SortedSet<string> Names()
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(Path.Combine(CommandGuideTests.Root(), "src", "ReactiveDB"), "*.cs", SearchOption.TopDirectoryOnly))
        {
            var text = File.ReadAllText(path);
            foreach (var match in QuotedName().EnumerateMatches(text))
            {
                var name = text.AsSpan(match.Index, match.Length).Trim('"').ToString();
                _ = names.Add(name);
                if (name.Length > EnginePrefix.Length && name.StartsWith(EnginePrefix, StringComparison.Ordinal))
                {
                    _ = names.Add(name[EnginePrefix.Length..]);
                }
            }
        }

        string[] found = [.. names];
        foreach (var name in found)
        {
            _ = names.Add(ListPrefix + name);
        }

        return names;
    }

    /// <summary>Tries a name as a function, as a word and as a table function.</summary>
    /// <param name="channel">Channel.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether the engine returned a value.</returns>
    private static async Task<bool> RunsAsync(IQueryChannel channel, string name)
    {
        foreach (var arguments in name.StartsWith(ListPrefix, StringComparison.Ordinal) ? Lists : Arguments)
        {
            if (await ReturnsAsync(channel, $"SELECT {name}({arguments})"))
            {
                return true;
            }
        }

        return await ReturnsAsync(channel, $"SELECT {name}") || await ReturnsAsync(channel, $"SELECT * FROM {name}()");
    }

    /// <summary>Runs a statement.</summary>
    /// <param name="channel">Channel.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Whether it returned rows without an error.</returns>
    private static async Task<bool> ReturnsAsync(IQueryChannel channel, string sql)
    {
        try
        {
            await foreach (var result in channel.ExecuteAsync(sql, new(1), CancellationToken.None))
            {
                if (result.Rows is not { } rows)
                {
                    continue;
                }

                _ = await rows.Rows.CountAsync(CancellationToken.None);
                return true;
            }

            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Finds names in quotation marks.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("\"[A-Z][A-Z0-9_]+\"")]
    private static partial Regex QuotedName();
}
