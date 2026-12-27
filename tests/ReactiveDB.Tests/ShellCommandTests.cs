// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Exercises dot commands through the public stream contract.</summary>
public sealed class ShellCommandTests
{
    /// <summary>Configured maximum number of active script files.</summary>
    private const int MaximumReadDepth = 16;

    /// <summary>A minimal positional SQL argument.</summary>
    private const string SimpleSql = "SELECT 1";

    /// <summary>Primary catalog name exposed by metadata.</summary>
    private const string PrimaryDatabase = "reactivedb";

    /// <summary>Near matches never dispatch a command, even when the spelling differs by only one character.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMisspelledCommands()
    {
        const string names = "help diagnostics open databases tables schema mode headers nullvalue separator once output read "
            + "backup restore prompt import timer echo bail print width maxrows quit exit";
        var input = new System.Text.StringBuilder();
        var count = 0;
        foreach (var name in names.Split(' '))
        {
            for (var i = 0; i < name.Length; i++)
            {
                _ = input.Append('.').Append(name.AsSpan(0, i)).Append('@').AppendLine(name[(i + 1)..]);
                count++;
            }
        }

        var result = await RunAsync(input.ToString());
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Output).IsEmpty();
        await Assert.That(result.Error.Split("Unknown command:").Length).IsEqualTo(count + 1);
    }

    /// <summary>Every documented mode can be selected by a dot command.</summary>
    /// <param name="mode">Mode name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("box")]
    [Arguments("table")]
    [Arguments("column")]
    [Arguments("line")]
    [Arguments("list")]
    [Arguments("csv")]
    [Arguments("tabs")]
    [Arguments("json")]
    [Arguments("jsonlines")]
    [Arguments("markdown")]
    [Arguments("html")]
    [Arguments("insert")]
    [Arguments("trash")]
    public async Task SelectMode(string mode)
    {
        var result = await RunAsync($".mode {mode}\nSELECT 1 AS value;\n");
        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Error).IsEqualTo(string.Empty);
        await Assert.That(result.Output.Length > 0).IsEqualTo(mode != "trash");
    }

    /// <summary>Invalid command arguments report a script failure and allow the next command.</summary>
    /// <param name="command">Invalid command.</param>
    /// <param name="message">Expected diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".unknown", "Unknown command")]
    [Arguments(".unknowns", "Unknown command")]
    [Arguments(".invalid-command", "Unknown command")]
    [Arguments(".", "Unknown command")]
    [Arguments(".help first second", "Expected zero or one help pattern")]
    [Arguments(".open", "Expected one argument")]
    [Arguments(".open invalid pair", "Expected one argument")]
    [Arguments(".mode", "Invalid output mode")]
    [Arguments(".mode invalid", "Invalid output mode")]
    [Arguments(".mode csv a b", "Invalid output mode")]
    [Arguments(".headers maybe", "Expected on or off")]
    [Arguments(".headers", "Expected one argument")]
    [Arguments(".nullvalue a b", "Expected one argument")]
    [Arguments(".separator", "Expected column")]
    [Arguments(".separator a b c", "Expected column")]
    [Arguments(".once", "Expected one argument")]
    [Arguments(".output", "Expected one argument")]
    [Arguments(".read", "Expected one argument")]
    [Arguments(".backup", "Expected one argument")]
    [Arguments(".restore", "Expected one argument")]
    [Arguments(".prompt one", "Expected main")]
    [Arguments(".timer maybe", "Expected on or off")]
    [Arguments(".echo maybe", "Expected on or off")]
    [Arguments(".bail maybe", "Expected on or off")]
    [Arguments(".width -1", "Expected a nonnegative integer")]
    [Arguments(".maxrows 2147483648", "Expected a nonnegative integer")]
    [Arguments(".maxrows", "Expected one argument")]
    [Arguments(".quit -1", "Expected a nonnegative integer")]
    [Arguments(".exit 1 2", "Expected one argument")]
    public async Task InvalidCommandContinues(string command, string message)
    {
        var result = await RunAsync($"{command}\n.print survived\n");
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Output).IsEqualTo("survived\n");
        await Assert.That(result.Error.Contains(message, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Rendering switches change subsequent results and diagnostics stay separate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenderingAndDiagnostics()
    {
        var result = await RunAsync(".help\n.mode list\n.headers off\n.separator '|' END\n.nullvalue missing\n.width 0 12\n.maxrows 0\n"
            + ".timer on\n.echo on\nSELECT 1 AS a, NULL AS b;\n.echo off\n.timer off\n.separator ','\n.headers on\n.mode insert target\nSELECT 2 AS value;\n.width\n");
        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output.Contains("1|missingEND", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Output.Contains("INSERT INTO", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Output.Contains("target", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Error.Contains(".open", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Error.Contains("Elapsed:", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Error.Contains(SimpleSql, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Both exit aliases stop reading and return the requested code.</summary>
    /// <param name="command">Exit command.</param>
    /// <param name="code">Expected code.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".quit", 0)]
    [Arguments(".exit 7", 7)]
    public async Task ExitStopsInput(string command, int code)
    {
        var result = await RunAsync($"{command}\n.print unreachable\n");
        await Assert.That(result.Code).IsEqualTo(code);
        await Assert.That(result.Output).IsEqualTo(string.Empty);
        await Assert.That(result.Error).IsEqualTo(string.Empty);
    }

    /// <summary>Bail can be enabled and disabled from the stream.</summary>
    /// <param name="setting">Bail setting.</param>
    /// <param name="expected">Expected result output.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("on", "")]
    [Arguments("off", "survived\n")]
    public async Task BailControlsContinuation(string setting, string expected)
    {
        var result = await RunAsync($".bail {setting}\n.unknown\n.print survived\n");
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Output).IsEqualTo(expected);
    }

    /// <summary>Persistent and one-shot destinations apply to metadata and literal output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OutputDestinations()
    {
        var directory = NewDirectory();
        var outputPath = Path.Combine(directory, "output.txt");
        var oncePath = Path.Combine(directory, "once.txt");
        try
        {
            var result = await RunAsync($".output '{outputPath}'\n.print file\n.once stdout\n.print terminal\n.print file-again\n.once '{oncePath}'\n.databases\n.output stdout\n.print final\n");
            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(result.Output).IsEqualTo("terminal\nfinal\n");
            await Assert.That(Normalize(await File.ReadAllTextAsync(outputPath))).IsEqualTo("file\nfile-again\n");
            await Assert.That((await File.ReadAllTextAsync(oncePath)).Contains(PrimaryDatabase, StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>A failed one-shot destination is consumed while failed persistent changes preserve the writer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OutputFailureRecovery()
    {
        var directory = NewDirectory();
        try
        {
            var file = Path.Combine(directory, "good.txt");
            var missing = Path.Combine(directory, "absent", "output.txt");
            var result = await RunAsync($".output '{file}'\n.output '{missing}'\n.print retained\n.once '{missing}'\n.print lost\n.print recovered\n.output stdout\n.print terminal\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output).IsEqualTo("terminal\n");
            await Assert.That(Normalize(await File.ReadAllTextAsync(file))).IsEqualTo("retained\nrecovered\n");
            await Assert.That(result.Error.Length > 0).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Metadata patterns are literal filters, and failed replacement keeps the existing database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataAndFailedOpen()
    {
        var directory = NewDirectory();
        try
        {
            var missing = Path.Combine(directory, "missing.dbrx");
            var result = await RunAsync($"""
                CREATE TABLE chosen(id INT);
                CREATE TABLE other(id INT);
                .mode list
                .headers off
                .tables chosen
                .schema chosen
                .tables unmatched
                .schema unmatched
                .open --readonly '{missing}'
                SELECT count(*) AS still_here FROM chosen;
                .open :memory:
                .databases
                """);
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output.Contains("chosen", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Output.Contains("other", StringComparison.Ordinal)).IsFalse();
            await Assert.That(result.Output.Contains(PrimaryDatabase, StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Error.Contains("Read-only database does not exist", StringComparison.Ordinal)).IsTrue();
            await Assert.That(File.Exists(missing)).IsFalse();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Nested reads detect canonical cycles and release paths after execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedReadsAndCycles()
    {
        var directory = NewDirectory();
        try
        {
            var outer = Path.Combine(directory, "outer.sql");
            var inner = Path.Combine(directory, "inner.sql");
            await File.WriteAllTextAsync(inner, ".print inner\n");
            await File.WriteAllTextAsync(outer, $".read '{inner}'\n.read '{Path.Combine(directory, ".", "outer.sql")}'\n.print outer\n");
            var result = await RunAsync($".read '{outer}'\n.read '{inner}'\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output).IsEqualTo("inner\nouter\ninner\n");
            await Assert.That(result.Error.Contains("canonical-path cycle", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>The script depth bound prevents recursive inclusion of distinct files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadDepthLimit()
    {
        var directory = NewDirectory();
        try
        {
            for (var index = 0; index <= MaximumReadDepth; index++)
            {
                var text = index == MaximumReadDepth ? ".print unreachable\n" : $".read '{Path.Combine(directory, $"{index + 1}.sql")}'\n";
                await File.WriteAllTextAsync(Path.Combine(directory, $"{index}.sql"), text);
            }

            var result = await RunAsync($".read '{Path.Combine(directory, "0.sql")}'\n.print survived\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output).IsEqualTo("survived\n");
            await Assert.That(result.Error.Contains("nesting limit", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Backup captures the selected snapshot and restore replaces a memory session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupAndRestore()
    {
        var directory = NewDirectory();
        try
        {
            var backup = Path.Combine(directory, "snapshot.dbrx");
            var result = await RunAsync($"""
                CREATE TABLE saved(id INT);
                INSERT INTO saved VALUES (1);
                .backup '{backup}'
                INSERT INTO saved VALUES (2);
                .restore '{backup}'
                .mode csv
                .headers off
                SELECT id FROM saved;
                .restore '{backup}'
                SELECT id FROM saved;
                """);
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output).IsEqualTo("1\n1\n");
            await Assert.That(result.Error.Contains("Restore requires a memory session", StringComparison.Ordinal)).IsTrue();
            await Assert.That(File.Exists(backup)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Failed restore validation leaves the active memory database usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidRestorePreservesMemory()
    {
        var directory = NewDirectory();
        try
        {
            var invalid = Path.Combine(directory, "invalid.dbrx");
            await File.WriteAllTextAsync(invalid, "invalid backup");
            var result = await RunAsync($"CREATE TABLE saved(id INT);\nINSERT INTO saved VALUES (3);\n.restore '{invalid}'\n.mode csv\n.headers off\nSELECT id FROM saved;\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output).IsEqualTo("3\n");
            await Assert.That(result.Error.Length > 0).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Explicit initialization runs first, and no-init disables even an explicit script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitInitialization()
    {
        var directory = NewDirectory();
        try
        {
            var init = Path.Combine(directory, "init.sql");
            await File.WriteAllTextAsync(init, ".print initialized\n");
            using var input = new StringReader(".print input\n");
            await using var output = new StringWriter(CultureInfo.InvariantCulture);
            await using var error = new StringWriter(CultureInfo.InvariantCulture);
            await Assert.That(await ShellApplication.RunAsync(["-init", init], input, output, error, CancellationToken.None)).IsEqualTo(0);
            await Assert.That(Normalize(output.ToString())).IsEqualTo("initialized\ninput\n");
            _ = output.GetStringBuilder().Clear();
            await Assert.That(await ShellApplication.RunAsync(["-init", init, "-no-init"], TextReader.Null, output, error, CancellationToken.None)).IsEqualTo(0);
            await Assert.That(output.ToString()).IsEqualTo(string.Empty);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Invocation switches preserve their parsed values and reject excess positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvocationOptions()
    {
        var options = new ShellOptions();
        options.Parse(["-readonly", "-bail", "-json", "-noheader", "-separator", "|", "-nullvalue", "missing", "db.dbrx", SimpleSql]);
        await Assert.That(options.ReadOnly).IsTrue();
        await Assert.That(options.Bail).IsTrue();
        await Assert.That(options.Render.Mode).IsEqualTo("json");
        await Assert.That(options.Render.Headers).IsFalse();
        await Assert.That(options.Render.Separator).IsEqualTo("|");
        await Assert.That(options.Render.NullValue).IsEqualTo("missing");
        await Assert.That(options.Path).IsEqualTo("db.dbrx");
        await Assert.That(options.Sql).IsEqualTo(SimpleSql);
        await Assert.That(static () => new ShellOptions().Parse([":memory:", SimpleSql, "extra"])).Throws<ArgumentException>();
        await Assert.That(static () => new ShellOptions().Parse(["-allow-env", "REACTIVEDB_TEST_SECRET"])).Throws<ArgumentException>();
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await ShellApplication.RunAsync(["-version"], TextReader.Null, TextWriter.Null, error, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(error.ToString().Contains("ReactiveDB shell", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Help filters match literal text and leave result output untouched.</summary>
    /// <param name="pattern">Literal substring.</param>
    /// <param name="expected">Matching help text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".print", ".print TEXT\n")]
    [Arguments("*", "")]
    [Arguments(".PRINT", "")]
    [Arguments("'; DROP TABLE saved; --", "")]
    public async Task HelpLiteralFilter(string pattern, string expected)
    {
        var escaped = pattern.Replace("'", "''", StringComparison.Ordinal);
        var result = await RunAsync($".help '{escaped}'\n.print result\n");
        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Error).IsEqualTo(expected);
        await Assert.That(result.Output).IsEqualTo("result\n");
    }

    /// <summary>Database listings include SQL attachments and one-shot output captures that listing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabasesReflectAttachments()
    {
        var directory = NewDirectory();
        try
        {
            var listing = Path.Combine(directory, "databases.json");
            var result = await RunAsync($"""
                .mode json
                ATTACH ':memory:' AS scratch;
                .once '{listing}'
                .databases
                DETACH scratch;
                .databases
                """);
            await Assert.That(result.Code).IsEqualTo(0);
            var attached = await File.ReadAllTextAsync(listing);
            await Assert.That(attached.Contains("scratch", StringComparison.Ordinal)).IsTrue();
            await Assert.That(attached.Contains(PrimaryDatabase, StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Output.Contains("scratch", StringComparison.Ordinal)).IsFalse();
            await Assert.That(result.Output.Contains(PrimaryDatabase, StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Error).IsEqualTo(string.Empty);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Runs an isolated batch session.</summary>
    /// <param name="script">Batch input.</param>
    /// <returns>Exit code and normalized channels.</returns>
    private static async Task<(int Code, string Output, string Error)> RunAsync(string script)
    {
        using var input = new StringReader(script);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = await ShellApplication.RunAsync(["-no-init"], input, output, error, CancellationToken.None);
        return (code, Normalize(output.ToString()), Normalize(error.ToString()));
    }

    /// <summary>Creates a unique directory owned by one test.</summary>
    /// <returns>Temporary directory path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string NewDirectory() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"shell-commands-{Guid.NewGuid():N}")).FullName;

    /// <summary>Normalizes platform line endings.</summary>
    /// <param name="value">Output text.</param>
    /// <returns>Normalized text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Normalize(string value) => value.Replace("\r", string.Empty, StringComparison.Ordinal);
}
