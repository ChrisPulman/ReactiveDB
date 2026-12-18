// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks static extension SQL recognition.</summary>
public sealed class SqlExtensionCommandTests
{
    /// <summary>Accepts supported verbs and trivia.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Commands()
    {
        foreach (var sql in new[]
        {
            "INSTALL spatial",
            "LOAD 'spatial';",
            "INSTALL AND LOAD \"spatial\"",
            "FORCE INSTALL spatial",
            "FORCE INSTALL AND LOAD spatial",
            "/* a /* b */ c */ LOAD--x\nspatial; -- done",
        })
        {
            await Assert.That(SqlExtensionCommand.TryParse(sql, out var command)).IsTrue();
            await Assert.That(command!.Name).IsEqualTo("spatial");
        }

        await Assert.That(SqlExtensionCommand.TryParse("SELECT 1", out _)).IsFalse();
        await Assert.That(SqlExtensionCommand.TryParse(string.Empty, out _)).IsFalse();
        await Assert.That(SqlExtensionCommand.TryParse(" /* trivia */ SELECT 1", out _)).IsFalse();
        await Assert.That(SqlExtensionCommand.TryParse("  SELECT 'unterminated", out _)).IsFalse();
        await Assert.That(SqlExtensionCommand.TryParse("LOAD abc_12", out _)).IsTrue();
        _ = SqlExtensionCommand.TryParse("FORCE INSTALL spatial", out var forced);
        await Assert.That(forced!.Force).IsTrue();
        await Assert.That(forced.Install).IsTrue();
        await Assert.That(forced.Load).IsFalse();
    }

    /// <summary>Rejects malformed statements and dynamic sources.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "INSTALL",
            "LOAD",
            "FORCE LOAD x",
            "LOAD 'x",
            "LOAD /*",
            "LOAD /* nested /* x */",
            "LOAD \"x",
            "LOAD'x'",
            "LOAD /* /",
            "LOAD /* *",
            "LOAD /* /x */",
            "LOAD /* *x */",
        })
        {
            await Assert.That(() => SqlExtensionCommand.TryParse(sql, out _)).Throws<FormatException>();
        }

        foreach (var sql in new[]
        {
            "LOAD '../x'",
            "LOAD 'https://host/x'",
            "LOAD \"a\"\"b\"",
            "LOAD 'a''b'",
            "LOAD ''",
            "LOAD 1",
            "LOAD x FROM repo",
            "LOAD x VERSION '1'",
            "LOAD x; LOAD y",
            "LOAD \"a/*x*/b\"",
            "LOAD a/**/b",
            "LOAD 'a--b'",
            "LOAD a.b",
            "LOAD _x",
            "LOAD \"x\"\"a\"",
        })
        {
            await Assert.That(() => SqlExtensionCommand.TryParse(sql, out _)).Throws<NotSupportedException>();
        }

        await Assert.That(static () => SqlExtensionCommand.TryParse(null!, out _)).Throws<ArgumentNullException>();
    }
}
