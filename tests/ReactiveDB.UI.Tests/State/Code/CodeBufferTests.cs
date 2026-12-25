// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks changes of the edited text and their undo.</summary>
public sealed class CodeBufferTests
{
    /// <summary>Number of changes.</summary>
    private const int Changes = 400;

    /// <summary>Largest length of a changed part.</summary>
    private const int LargestPart = 12;

    /// <summary>Factor of the repeatable sequence of numbers.</summary>
    private const int Factor = 1_103_515_245;

    /// <summary>Step of the repeatable sequence of numbers.</summary>
    private const int Step = 12_345;

    /// <summary>Low bits of a number that repeat too often.</summary>
    private const int WeakBits = 16;

    /// <summary>Text for commands that change lines.</summary>
    private const string Lines = "one\ntwo\nthree";

    /// <summary>Characters of inserted texts.</summary>
    private const string Characters = "ab '\"-/*\n$;(";

    /// <summary>Every change equals the same change of a string, and undo and redo return through the same texts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangesEqualStrings()
    {
        using var buffer = new CodeBuffer();
        var expected = "SELECT 1;\n/* one\ntwo */ SELECT 'a\nb';\n";
        buffer.Load(expected);
        var versions = new List<string> { expected };
        var states = new CodeStates(buffer.Text, CodeSyntax.Native);
        using var changed = buffer.Changed.Subscribe(splice => states.Change(splice));
        var number = 1;
        for (var change = 0; change < Changes; change++)
        {
            var start = Next(expected.Length + 1);
            var end = Math.Min(expected.Length, start + Next(LargestPart));
            var text = string.Create(Next(LargestPart), 0, (span, _) =>
            {
                foreach (ref var character in span)
                {
                    character = Characters[Next(Characters.Length)];
                }
            });
            if (start == end && text.Length == 0)
            {
                continue;
            }

            buffer.Replace(buffer.Text.Position(start), buffer.Text.Position(end), text);
            expected = string.Concat(expected.AsSpan(0, start), text, expected.AsSpan(end));
            versions.Add(expected);
            await Assert.That(buffer.Text.ToString()).IsEqualTo(expected);
            await Assert.That(Describe(buffer.Text, states)).IsEqualTo(Describe(buffer.Text, new(buffer.Text, CodeSyntax.Native)));
        }

        for (var version = versions.Count - 1; version > 0; version--)
        {
            _ = buffer.Undo();
            await Assert.That(buffer.Text.ToString()).IsEqualTo(versions[version - 1]);
        }

        await Assert.That(buffer.CanUndo).IsFalse();
        await Assert.That(buffer.IsSaved).IsTrue();
        while (buffer.Redo())
        {
            await Assert.That(buffer.CanUndo).IsTrue();
        }

        await Assert.That(buffer.Text.ToString()).IsEqualTo(expected);

        int Next(int limit)
        {
            number = unchecked((number * Factor) + Step);
            return (number >>> WeakBits) % limit;
        }
    }

    /// <summary>Typed letters are undone together, and a saved text is known again after undo.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypingIsOneStep()
    {
        using var buffer = new CodeBuffer();
        buffer.Load("a\r\nb");
        await Assert.That(buffer.Text.FileEnding).IsEqualTo("\r\n");
        await Assert.That(buffer.Text.ToString()).IsEqualTo("a\nb");
        buffer.Selection = new(buffer.Text.End);
        foreach (var letter in "select")
        {
            buffer.Type(letter.ToString());
        }

        await Assert.That(buffer.IsSaved).IsFalse();
        await Assert.That(buffer.Undo()).IsTrue();
        await Assert.That(buffer.Text.ToString()).IsEqualTo("a\nb");
        await Assert.That(buffer.IsSaved).IsTrue();
    }

    /// <summary>Commands for lines work on the selection and are one step each.</summary>
    /// <param name="command">Name of the command.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("indent", "    one\n    two\nthree")]
    [Arguments("comment", "-- one\n-- two\nthree")]
    [Arguments("move", "three\none\ntwo")]
    [Arguments("duplicate", "one\ntwo\none\ntwo\nthree")]
    [Arguments("delete", "three")]
    public async Task LineCommands(string command, string expected)
    {
        using var buffer = new CodeBuffer();
        buffer.Load(Lines);
        buffer.Selection = new(new(0, 1), new(1, 1));
        Action<CodeBuffer> run = command switch
        {
            "indent" => CodeCommands.Indent,
            "comment" => CodeCommands.ToggleComment,
            "move" => static target => CodeCommands.MoveLines(target, true),
            "duplicate" => static target => CodeCommands.DuplicateLines(target, true),
            _ => CodeCommands.DeleteLines,
        };
        run(buffer);
        await Assert.That(buffer.Text.ToString()).IsEqualTo(expected);
        if (command is "comment")
        {
            run(buffer);
            await Assert.That(buffer.Text.ToString()).IsEqualTo(Lines);
            _ = buffer.Undo();
        }

        _ = buffer.Undo();
        await Assert.That(buffer.Text.ToString()).IsEqualTo(Lines);
        await Assert.That(buffer.CanUndo).IsFalse();
    }

    /// <summary>Words are found in both directions and across lines.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MovesByWords()
    {
        var text = new CodeText();
        _ = text.Replace(default, default, "SELECT a_b,\n  'x'");
        var places = new List<int>();
        for (var position = default(CodePosition); position != text.End;)
        {
            position = CodeMotion.Word(text, position, true);
            places.Add(text.Offset(position));
        }

        await Assert.That(string.Join(' ', places)).IsEqualTo("7 10 11 12 14 15 16 17");
        await Assert.That(text.Offset(CodeMotion.Word(text, new(0, "SELECT a_b".Length), false))).IsEqualTo("SELECT ".Length);
        await Assert.That(CodeMotion.WordAt(text, new(0, "SELECT a".Length))).IsEqualTo(new(new(0, "SELECT ".Length), new(0, "SELECT a_b".Length)));
    }

    /// <summary>Lists the state at the start of each line.</summary>
    /// <param name="text">Text.</param>
    /// <param name="states">States.</param>
    /// <returns>States as text.</returns>
    private static string Describe(CodeText text, CodeStates states)
    {
        var result = new int[text.Count];
        for (var line = 0; line < result.Length; line++)
        {
            result[line] = states.Start(line);
        }

        return string.Join(' ', result);
    }
}
