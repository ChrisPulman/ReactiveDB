// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Checks the shell option that allows SQL file transfer inside one folder.</summary>
public sealed class ShellTransferTests
{
    /// <summary>Option that names the allowed folder.</summary>
    private const string AllowFiles = "-allow-files";

    /// <summary>Option that skips the user startup file.</summary>
    private const string NoInit = "-no-init";

    /// <summary>Exit code of an invalid invocation.</summary>
    private const int InvocationFailure = 2;

    /// <summary>Table used by every transfer.</summary>
    private const string Create = "CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO items VALUES (1, 'one'), (2, 'two');";

    /// <summary>Without the option every transfer statement stays refused.</summary>
    /// <param name="statement">Transfer statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("COPY items TO 'items.parquet'")]
    [Arguments("COPY items FROM 'items.parquet'")]
    [Arguments("EXPORT DATABASE 'exported'")]
    [Arguments("IMPORT DATABASE 'exported'")]
    public async Task RefusedByDefault(string statement)
    {
        var (code, _, error) = await RunAsync([NoInit], $"{Create}\n{statement};\n");
        await Assert.That(code).IsEqualTo(1);
        await Assert.That(error).Contains("InterchangeUnsupported");
    }

    /// <summary>Copies a table and a whole database between two database files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransfersInsideFolder()
    {
        using var root = new TransferRoot();
        using var databases = new TransferRoot();
        string[] options = [NoInit, AllowFiles, root.Path];
        var first = await RunAsync([.. options, databases.Combine("a.dbrx")], $"{Create}\nCOPY items TO 'items.parquet';\nEXPORT DATABASE 'exported' (FORMAT parquet);\n");
        await Assert.That(first).IsEqualTo((0, string.Empty, string.Empty));
        await Assert.That(File.Exists(root.Combine("items.parquet"))).IsTrue();
        const string import = "IMPORT DATABASE 'exported';\nDELETE FROM items;\nCOPY items FROM 'items.parquet';\nSELECT label FROM items ORDER BY id;\n";
        var second = await RunAsync([.. options, databases.Combine("b.dbrx")], import);
        await Assert.That(second).IsEqualTo((0, "one\ntwo\n", string.Empty));
    }

    /// <summary>The folder stays allowed after another database is opened. A read-only session refuses transfer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsFolderForEveryDatabase()
    {
        const int exports = 2;
        using var root = new TransferRoot();
        using var databases = new TransferRoot();
        var path = databases.Combine("a.dbrx");
        var input = $"{Create}\nCOPY items TO 'memory.csv';\n.open '{path}'\n{Create}\nCOPY items TO 'file.csv';\n.open :memory:\n.open --readonly '{path}'\nCOPY items TO 'readonly.csv';\n";
        var result = await RunAsync([NoInit, AllowFiles, root.Path], input);
        await Assert.That(result).IsEqualTo((1, string.Empty, "A mutation requires a single writable catalog.\n"));
        await Assert.That(Directory.GetFiles(root.Path).Length).IsEqualTo(exports);
    }

    /// <summary>Paths that leave the folder are refused and create nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesOutsideFolder()
    {
        const int statements = 4;
        using var parent = new TransferRoot();
        var allowed = Directory.CreateDirectory(parent.Combine("Allowed")).FullName;
        _ = Directory.CreateDirectory(parent.Combine("Allowed2"));
        var link = Path.Combine(allowed, "link");
        _ = Directory.CreateSymbolicLink(link, Directory.CreateDirectory(parent.Combine("target")).FullName);
        string[] paths =
        [
            "../outside.csv",
            "sub/../../outside.csv",
            parent.Combine("outside.csv"),
            parent.Combine("Allowed2/outside.csv"),
            "../allowed/case.csv",
            parent.Combine("ALLOWED/case.csv"),
            "link/outside.csv",
        ];
        foreach (var path in paths)
        {
            var script = $"{Create}\nCOPY items TO '{path}';\nEXPORT DATABASE '{path}';\nCOPY items FROM '{path}';\nIMPORT DATABASE '{path}';\n";
            var (code, _, error) = await RunAsync([NoInit, AllowFiles, allowed], script);
            await Assert.That(code).IsEqualTo(1);
            var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(statements);
            await Assert.That(lines).ContainsOnly(static line =>
                line is "The path is outside the file transfer root." or "Transfer paths cannot pass through links.");
        }

        Directory.Delete(link);
        await Assert.That(Directory.GetFiles(parent.Path, "*", SearchOption.AllDirectories)).IsEmpty();
    }

    /// <summary>An unusable or repeated folder is an invocation error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidFolder()
    {
        using var root = new TransferRoot();
        string[][] cases =
        [
            [AllowFiles],
            [AllowFiles, string.Empty],
            [AllowFiles, root.Combine("missing")],
            [AllowFiles, Path.GetPathRoot(root.Path)!],
            [AllowFiles, root.Path, AllowFiles, root.Path],
        ];
        foreach (var args in cases)
        {
            var (code, _, error) = await RunAsync(args, string.Empty);
            await Assert.That(code).IsEqualTo(InvocationFailure);
            await Assert.That(error).IsNotEmpty();
        }
    }

    /// <summary>The usage text names the option.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HelpNamesOption()
    {
        var (_, _, error) = await RunAsync(["-help"], string.Empty);
        await Assert.That(error).Contains("-allow-files FOLDER");
    }

    /// <summary>Runs one shell invocation.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="script">Standard input.</param>
    /// <returns>Exit code, results and diagnostics with portable line ends.</returns>
    private static async Task<(int Code, string Output, string Error)> RunAsync(string[] args, string script)
    {
        using var input = new StringReader(script);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = await ShellApplication.RunAsync(args, input, output, error, CancellationToken.None);
        return (code, output.ToString().ReplaceLineEndings("\n"), error.ToString().ReplaceLineEndings("\n"));
    }
}
