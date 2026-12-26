// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>OPS-08 and OPS-10 stream and framing contracts.</summary>
public sealed class ShellApplicationTests
{
    /// <summary>SQL shell MemoryPath value.</summary>
    private const string MemoryPath = ":memory:";

    /// <summary>Expected NoInit literal.</summary>
    private const string NoInit = "-no-init";

    /// <summary>Default initialization remains optional and cancellation interrupts a batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StartupAndCancellation()
    {
        const int interrupted = 130;
        using var directory = new TransferRoot();
        var path = directory.Combine(".reactivedbrc");
        var home = Path.GetDirectoryName(path)!;
        await Assert.That(ShellApplication.InitializationFile(null, home)).IsNull();
        await File.WriteAllTextAsync(path, ".print ready");
        await Assert.That(ShellApplication.InitializationFile(null, home)).IsEqualTo(path);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var code = await ShellApplication.RunAsync([NoInit, MemoryPath, "SELECT 1"], TextReader.Null, TextWriter.Null, TextWriter.Null, source.Token);
        await Assert.That(code).IsEqualTo(interrupted);
    }

    /// <summary>Comment-only input leaves command dispatch available and trailing comments do not fail EOF.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommentOnlyInput()
    {
        using var input = new StringReader("-- before\n/* nested /* inner */ done */\n.print visible\nSELECT 1 AS value; -- trailing\n");
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var diagnostics = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await ShellApplication.RunAsync([NoInit], input, output, diagnostics, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(output.ToString().Contains("visible", StringComparison.Ordinal)).IsTrue();
        await Assert.That(diagnostics.ToString()).IsEqualTo(string.Empty);
    }

    /// <summary>Trivia framing distinguishes complete comments from SQL and unfinished comments.</summary>
    /// <param name="text">Buffered text.</param>
    /// <param name="trivia">Expected trivia classification.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", true)]
    [Arguments(" \r\n\t", true)]
    [Arguments("-- end", true)]
    [Arguments("-- comment\n/* nested /* a */ b */", true)]
    [Arguments("/* unfinished", false)]
    [Arguments("SELECT 1", false)]
    [Arguments("/* done */ SELECT", false)]
    public async Task Trivia(string text, bool trivia) => await Assert.That(ShellInput.IsTrivia(text)).IsEqualTo(trivia);

    /// <summary>Both platform path comparison policies are testable on every OS.</summary>
    /// <param name="windows">Whether Windows path rules apply.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PathComparison(bool windows) => await Assert.That(ShellPaths.Comparer(windows).Equals("Script.SQL", "script.sql")).IsEqualTo(windows);

    /// <summary>The executable entry point reports usage without opening a database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EntryPoint() => await Assert.That(await ReactiveDB.Shell.Program.Main(["-help"])).IsEqualTo(0);

    /// <summary>An interrupt cancels the session without terminating the host.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Interrupt()
    {
        using var source = new ShellInterrupt(false);
        var signal = new PosixSignalContext(PosixSignal.SIGINT);
        ReactiveDB.Shell.Program.Interrupt(source)(signal);
        await Assert.That(signal.Cancel).IsTrue();
        await Assert.That(source.Token.IsCancellationRequested).IsTrue();
        using var terminal = new ShellInterrupt(true);
        var query = terminal.QueryToken;
        terminal.Cancel();
        await Assert.That(query.IsCancellationRequested).IsTrue();
        await Assert.That(terminal.QueryToken.IsCancellationRequested).IsFalse();
        await Assert.That(terminal.Token.IsCancellationRequested).IsFalse();
    }

    /// <summary>CSV invocation keeps results and errors on distinct channels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CsvInvocation()
    {
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = await ShellApplication.RunAsync([NoInit, "-csv", "-header", MemoryPath, "SELECT 1 AS value"], TextReader.Null, output, error, CancellationToken.None);
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output.ToString().Replace("\r", string.Empty, StringComparison.Ordinal)).IsEqualTo("value\n1\n");
        await Assert.That(error.ToString()).IsEqualTo(string.Empty);
        _ = output.GetStringBuilder().Clear();
        code = await ShellApplication.RunAsync([NoInit, MemoryPath, "SELECT FROM"], TextReader.Null, output, error, CancellationToken.None);
        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output.ToString()).IsEqualTo(string.Empty);
        await Assert.That(error.ToString().Length > 0).IsTrue();
    }

    /// <summary>Invalid invocation is rejected before creating a database.</summary>
    /// <param name="argument">Invalid argument.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-unknown")]
    [Arguments("-init")]
    [Arguments("-separator")]
    [Arguments("-nullvalue")]
    [Arguments("-allow-env")]
    public async Task InvalidInvocation(string argument)
    {
        const int invalid = 2;
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await ShellApplication.RunAsync([argument], TextReader.Null, TextWriter.Null, error, CancellationToken.None)).IsEqualTo(invalid);
        await Assert.That(error.ToString().Length > 0).IsTrue();
    }

    /// <summary>One-shot output is retained across SQL failure then consumed by the first result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OnceOutput()
    {
        var path = Path.Combine(Path.GetTempPath(), $"shell-{Guid.NewGuid():N}.json");
        try
        {
            using var input = new StringReader($".mode json\n.once '{path}'\nSELECT FROM;\nSELECT 1 AS first;\nSELECT 2 AS second;\n");
            await using var output = new StringWriter(CultureInfo.InvariantCulture);
            await using var error = new StringWriter(CultureInfo.InvariantCulture);
            await Assert.That(await ShellApplication.RunAsync([NoInit], input, output, error, CancellationToken.None)).IsEqualTo(1);
            await Assert.That(await File.ReadAllTextAsync(path)).Contains("first");
            await Assert.That(output.ToString().Contains("second", StringComparison.Ordinal)).IsTrue();
            await Assert.That(output.ToString().Contains("first", StringComparison.Ordinal)).IsFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Dot commands never run within incomplete SQL and EOF is an error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnfinishedSql()
    {
        using var input = new StringReader("SELECT 'unfinished\n.quit\n");
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await ShellApplication.RunAsync([NoInit], input, TextWriter.Null, error, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(error.ToString().Contains("Unfinished SQL", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Framing recognizes nested comments, quotes and dollar strings.</summary>
    /// <param name="sql">Input text.</param>
    /// <param name="length">Last complete boundary.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT ';'", 0)]
    [Arguments("SELECT 'a'';b';", 15)]
    [Arguments("-- ;\nSELECT 1;", 14)]
    [Arguments("/* ; /* ; */ ; */ SELECT 1;", 27)]
    [Arguments("SELECT $$;$$;", 13)]
    [Arguments("SELECT $tag$;$tag$;", 19)]
    [Arguments("SELECT \"a\"\";b\";", 15)]
    [Arguments("SELECT $name", 0)]
    public async Task Framing(string sql, int length) => await Assert.That(ShellInput.CompleteLength(sql)).IsEqualTo(length);

    /// <summary>Tokenizer handles escaped quotes, empty arguments and literal path separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tokenizer()
    {
        var args = ShellInput.Tokenize(" .print 'a''b' \"\" C:\\data\\file ");
        await Assert.That(string.Join('|', args)).IsEqualTo(".print|a'b||C:\\data\\file");
        await Assert.That(ShellInput.Tokenize(string.Empty).Count).IsEqualTo(0);
        await Assert.That(static () => ShellInput.Tokenize(".print 'unfinished")).Throws<FormatException>();
    }
}
