// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Shell;

/// <summary>Dot-command implementations.</summary>
internal sealed partial class ShellSession
{
    /// <summary>Displays help, optionally filtered by a literal substring.</summary>
    /// <param name="values">Zero or one literal pattern.</param>
    /// <returns>Help output completion.</returns>
    /// <exception cref="FormatException">More than one pattern is supplied.</exception>
    private async Task RunHelpAsync(string[] values)
    {
        if (values.Length > 1)
        {
            throw new FormatException("Expected zero or one help pattern.");
        }

        foreach (var help in HelpLines)
        {
            if (values.Length == 0 || help.Contains(values[0], StringComparison.Ordinal))
            {
                await diagnostics.WriteLineAsync(help).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Executes the .open command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunOpenAsync(string[] values, CancellationToken token) =>
        OpenAsync(values.Length == PairCount && values[0] == "--readonly" ? values[1] : One(values), values.Length == PairCount, token);

    /// <summary>Executes the .databases command.</summary>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunDatabasesAsync(CancellationToken token) => ExecuteAsync("SELECT * FROM reactivedb_databases()", token);

    /// <summary>Executes the .tables command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private async Task RunTablesAsync(string[] values, CancellationToken token)
    {
        var rows = await _connection.ExecuteScriptAsync("SHOW TABLES", token).ConfigureAwait(false);
        foreach (var result in rows)
        {
            var selected = new List<IReadOnlyDictionary<string, object?>>();
            foreach (var row in result.Rows)
            {
                if (Matches(row, values))
                {
                    selected.Add(row);
                }
            }

            await ResultAsync(writer => ShellRenderer.Render(writer, selected, _render)).ConfigureAwait(false);
        }
    }

    /// <summary>Executes the .schema command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private async Task RunSchemaAsync(string[] values, CancellationToken token)
    {
        const string query = "SELECT table_name AS name, sql FROM reactivedb_tables() "
            + "UNION ALL SELECT view_name AS name, sql FROM reactivedb_views()";
        var definitions = await _connection.ExecuteScriptAsync(query, token).ConfigureAwait(false);
        await ResultAsync(writer =>
        {
            foreach (var result in definitions)
            {
                foreach (var row in result.Rows)
                {
                    var name = (string)row["name"]!;
                    if (values.Length == 0 || name.Contains(values[0], StringComparison.Ordinal))
                    {
                        writer.WriteLine($"{Convert.ToString(row["sql"], CultureInfo.InvariantCulture)};");
                    }
                }
            }
        }).ConfigureAwait(false);
    }

    /// <summary>Executes the .mode command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunModeAsync(string[] values)
    {
        if (values.Length is < 1 or > PairCount || !IsMode(values[0]))
        {
            throw new FormatException("Invalid output mode.");
        }

        _render = _render with { Mode = values[0], InsertTable = values.Length == PairCount ? values[1] : "result" };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .headers command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunHeadersAsync(string[] values)
    {
        _render = _render with { Headers = Toggle(values) };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .nullvalue command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunNullvalueAsync(string[] values)
    {
        _render = _render with { NullValue = One(values) };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .separator command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunSeparatorAsync(string[] values)
    {
        if (values.Length is < 1 or > PairCount)
        {
            throw new FormatException("Expected column and optional row separator.");
        }

        _render = _render with { Separator = values[0], RowSeparator = values.Length == PairCount ? values[1] : System.Environment.NewLine };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .once command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunOnceAsync(string[] values)
    {
        _once = One(values);
        return Task.CompletedTask;
    }

    /// <summary>Executes the .output command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private async Task RunOutputAsync(string[] values)
    {
        var destination = One(values);
        var writer = destination == "stdout" ? null : new StreamWriter(destination, false, new UTF8Encoding(false));
        if (_ownedOutput is not null)
        {
            await _ownedOutput.DisposeAsync().ConfigureAwait(false);
        }

        _ownedOutput = writer;
    }

    /// <summary>Executes the .read command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunReadAsync(string[] values, CancellationToken token) => ReadFileAsync(One(values), token);

    /// <summary>Executes the .backup command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunBackupAsync(string[] values, CancellationToken token) => DatabaseBackup.WriteAsync(_file?.Current ?? _memory.Current, One(values), new(), token).AsTask();

    /// <summary>Executes the .restore command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private async Task RunRestoreAsync(string[] values, CancellationToken token)
    {
        if (_path != MemoryPath)
        {
            throw new NotSupportedException("Restore requires a memory session; use .open :memory: first. The restored database can then be saved with .backup.");
        }

        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"reactivedb-restore-{Guid.NewGuid():N}")).FullName;
        _restoreDirectories.Add(directory);
        var restorePath = Path.Combine(directory, "restored.dbrx");
        await using (var source = File.OpenRead(One(values)))
        {
            await DatabaseRestore.RestoreAsync(source, restorePath, new(), token).ConfigureAwait(false);
        }

        await OpenAsync(restorePath, false, token).ConfigureAwait(false);
    }

    /// <summary>Executes the .import command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunImportAsync(string[] values, CancellationToken token) => ShellImport.ExecuteAsync(_connection, values, diagnostics, token);

    /// <summary>Executes the .timer command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunTimerAsync(string[] values)
    {
        _timer = Toggle(values);
        return Task.CompletedTask;
    }

    /// <summary>Executes the .echo command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunEchoAsync(string[] values)
    {
        _echo = Toggle(values);
        return Task.CompletedTask;
    }

    /// <summary>Executes the .bail command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunBailAsync(string[] values)
    {
        _bail = Toggle(values);
        return Task.CompletedTask;
    }

    /// <summary>Executes the .print command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task RunPrintAsync(string[] values) => ResultAsync(writer => writer.WriteLine(string.Join(' ', values)));

    /// <summary>Executes the .width command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunWidthAsync(string[] values)
    {
        var widths = new int[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            widths[index] = ParseNonnegative(values[index]);
        }

        _render = _render with { Widths = widths };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .maxrows command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunMaxrowsAsync(string[] values)
    {
        _render = _render with { MaxRows = ParseNonnegative(One(values)) };
        return Task.CompletedTask;
    }

    /// <summary>Executes the .exit command.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">The command arguments are invalid.</exception>
    /// <exception cref="NotSupportedException">The requested operation is unavailable.</exception>
    private Task RunExitAsync(string[] values)
    {
        ExitCode = values.Length == 0 ? ExitCode : ParseNonnegative(One(values));
        _quit = true;
        return Task.CompletedTask;
    }

    /// <summary>Sets interactive prompt strings.</summary>
    /// <param name="values">Main and continuation prompt strings.</param>
    /// <returns>Command completion.</returns>
    /// <exception cref="FormatException">Exactly two prompts were not supplied.</exception>
    private Task RunPromptAsync(string[] values)
    {
        if (values.Length != PairCount)
        {
            throw new FormatException("Expected main and continuation prompts.");
        }

        _prompt = values[0];
        _continuationPrompt = values[1];
        return Task.CompletedTask;
    }
}
