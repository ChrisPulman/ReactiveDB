// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Exercises file replacement, readonly bindings and remaining command dispatch paths.</summary>
public sealed class ShellSessionPathTests
{
    /// <summary>Run without user startup files.</summary>
    private const string NoInit = "-no-init";

    /// <summary>Process status for an interrupted invocation.</summary>
    private const int InterruptedExit = 130;

    /// <summary>Batch interruption and cancelled interactive lifetimes terminate rather than recover.</summary>
    /// <param name="interactive">Whether a terminal is active.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InterruptedLifetime(bool interactive)
    {
        using var interrupt = new ShellInterrupt(interactive);
        using var lifetime = new CancellationTokenSource();
        using var input = new FailureReader(interactive ? lifetime.Cancel : interrupt.Cancel);
        var token = interactive ? lifetime.Token : interrupt.Token;
        var code = await ShellApplication.RunAsync([NoInit], input, TextWriter.Null, TextWriter.Null, interrupt, token);
        await Assert.That(code).IsEqualTo(InterruptedExit);
    }

    /// <summary>A cancelled selection disposes a candidate without retaining the file lease.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelledSelection()
    {
        using var root = new TransferRoot();
        var path = root.Combine("candidate.dbrx");
        var stopped = new CancellationToken(true);
        await using var memory = new DatabaseConnection(new Database());
        await Assert.That(async () => await ShellSession.SelectReadOnlyAsync(memory, null, stopped)).Throws<OperationCanceledException>();
        await using var connection = new DatabaseConnection(new Database());
        await using var file = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(async () => await ShellSession.SelectReadOnlyAsync(connection, file, stopped)).Throws<OperationCanceledException>();
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(reopened.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Unfiltered listings and continuation prompts use independent output streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromptAndListing()
    {
        using var interrupt = new ShellInterrupt(true);
        using var input = new StringReader(".prompt main more\nCREATE TABLE example(\nid INTEGER);\n.tables\n");
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var diagnostics = new StringWriter(CultureInfo.InvariantCulture);
        var code = await ShellApplication.RunAsync([NoInit], input, output, diagnostics, interrupt, interrupt.Token);
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output.ToString()).Contains("example");
        await Assert.That(diagnostics.ToString()).Contains("more");
    }

    /// <summary>The import command dispatches to the validated importer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportDispatch()
    {
        var result = await RunAsync(".import\n");
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Error.Length > 0).IsTrue();
    }

    /// <summary>Attachment keywords without a separator are routed and rejected by their own parser.</summary>
    /// <param name="sql">Incomplete attachment command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ATTACH")]
    [Arguments("DETACH")]
    public async Task AttachmentWithoutTerminator(string sql)
    {
        var code = await ShellApplication.RunAsync([NoInit, ":memory:", sql], TextReader.Null, TextWriter.Null, TextWriter.Null, CancellationToken.None);
        await Assert.That(code).IsEqualTo(1);
    }

    /// <summary>Readonly files are selected without mutating their contents and file switches release ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileReadonlyAndBackup()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"shell-path-{Guid.NewGuid():N}")).FullName;
        try
        {
            var path = Path.Combine(directory, "data.dbrx");
            var backup = Path.Combine(directory, "backup.dbrx");
            var script = $".open '{path}'\nCREATE TABLE saved(id BIGINT);\nINSERT INTO saved VALUES (9);\n.backup '{backup}'\n"
                + $".open :memory:\n.open --readonly '{path}'\nSELECT id FROM saved;\n.open :memory:\n";
            var result = await RunAsync(script);
            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(result.Output.Contains('9')).IsTrue();
            await Assert.That(File.Exists(backup)).IsTrue();
            result = await RunAsync($".open --readonly '{path}'\nINSERT INTO saved VALUES (10);\nSELECT id FROM saved;\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(result.Output.Contains('9')).IsTrue();
            await Assert.That(result.Output.Contains("10", StringComparison.Ordinal)).IsFalse();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A readonly memory session rejects writes and remains queryable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadonlyMemory()
    {
        var result = await RunAsync("CREATE TABLE denied(id BIGINT);\nSELECT 4;\n", "-readonly");
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Output.Contains('4')).IsTrue();
    }

    /// <summary>Disposal flushes owned output and a failed file open preserves the active memory catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OwnedOutputAndFailedOpen()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"shell-output-{Guid.NewGuid():N}")).FullName;
        try
        {
            var output = Path.Combine(directory, "output.txt");
            var missing = Path.Combine(directory, "missing.dbrx");
            var result = await RunAsync($"CREATE TABLE kept(id BIGINT);\n.open --readonly '{missing}'\n.output '{output}'\n.print retained\n");
            await Assert.That(result.Code).IsEqualTo(1);
            await Assert.That(await File.ReadAllTextAsync(output)).IsEqualTo($"retained{Environment.NewLine}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Metadata filters exclude nonmatching names and prompt settings work in batch mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyMetadataAndPrompt()
    {
        var result = await RunAsync(".prompt 'main ' 'more '\n.tables absent\nCREATE TABLE present(id BIGINT);\n.tables absent\n.schema absent\n.quit\n");
        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).IsEqualTo(string.Empty);
        await Assert.That(result.Error).IsEqualTo(string.Empty);
    }

    /// <summary>Attachment errors report diagnostics and valid attachments detach cleanly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachmentRouting()
    {
        var result = await RunAsync("ATTACH;\nDETACH missing;\nATTACH ':memory:' AS extra;\n.databases\nDETACH extra;\n");
        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Output.Contains("extra", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Runs an isolated stream session.</summary>
    /// <param name="script">Input commands.</param>
    /// <param name="options">Additional invocation options.</param>
    /// <returns>Exit code and both output channels.</returns>
    private static async Task<(int Code, string Output, string Error)> RunAsync(string script, params string[] options)
    {
        using var input = new StringReader(script);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        var arguments = new List<string> { NoInit };
        arguments.AddRange(options);
        var code = await ShellApplication.RunAsync(arguments, input, output, error, CancellationToken.None);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>Raises a deterministic input cancellation.</summary>
    /// <param name="cancel">Cancels the selected lifetime.</param>
    private sealed class FailureReader(Action cancel) : TextReader
    {
        /// <inheritdoc/>
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cancel();
            return ValueTask.FromException<string?>(new OperationCanceledException());
        }
    }
}
