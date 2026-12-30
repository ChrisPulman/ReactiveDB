// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ReactiveDB.Shell;

/// <summary>Owns one stream session and its database connections.</summary>
/// <param name="output">Borrowed result channel.</param>
/// <param name="diagnostics">Borrowed diagnostic channel.</param>
/// <param name="options">Validated invocation options.</param>
/// <param name="interrupt">Optional terminal interrupt controller.</param>
internal sealed partial class ShellSession(TextWriter output, TextWriter diagnostics, ShellOptions options, ShellInterrupt? interrupt = null) : IAsyncDisposable
{
    /// <summary>Maximum script nesting.</summary>
    private const int MaximumReadDepth = 16;

    /// <summary>Memory database path marker.</summary>
    private const string MemoryPath = ":memory:";

    /// <summary>Argument count for paired command options.</summary>
    private const int PairCount = 2;

    /// <summary>Exact dot-command spellings and their handlers. Arguments never participate in dispatch.</summary>
    private static readonly FrozenDictionary<string, Func<ShellSession, string[], CancellationToken, Task>> Commands =
        new Dictionary<string, Func<ShellSession, string[], CancellationToken, Task>>
        {
            [".help"] = static (session, values, _) => session.RunHelpAsync(values),
            [".open"] = static (session, values, token) => session.RunOpenAsync(values, token),
            [".databases"] = static (session, _, token) => session.RunDatabasesAsync(token),
            [".tables"] = static (session, values, token) => session.RunTablesAsync(values, token),
            [".schema"] = static (session, values, token) => session.RunSchemaAsync(values, token),
            [".mode"] = static (session, values, _) => session.RunModeAsync(values),
            [".headers"] = static (session, values, _) => session.RunHeadersAsync(values),
            [".nullvalue"] = static (session, values, _) => session.RunNullvalueAsync(values),
            [".separator"] = static (session, values, _) => session.RunSeparatorAsync(values),
            [".once"] = static (session, values, _) => session.RunOnceAsync(values),
            [".output"] = static (session, values, _) => session.RunOutputAsync(values),
            [".read"] = static (session, values, token) => session.RunReadAsync(values, token),
            [".backup"] = static (session, values, token) => session.RunBackupAsync(values, token),
            [".restore"] = static (session, values, token) => session.RunRestoreAsync(values, token),
            [".diagnostics"] = static (session, values, token) => session.WriteDiagnosticsAsync(One(values), token),
            [".prompt"] = static (session, values, _) => session.RunPromptAsync(values),
            [".import"] = static (session, values, token) => session.RunImportAsync(values, token),
            [".timer"] = static (session, values, _) => session.RunTimerAsync(values),
            [".echo"] = static (session, values, _) => session.RunEchoAsync(values),
            [".bail"] = static (session, values, _) => session.RunBailAsync(values),
            [".print"] = static (session, values, _) => session.RunPrintAsync(values),
            [".width"] = static (session, values, _) => session.RunWidthAsync(values),
            [".maxrows"] = static (session, values, _) => session.RunMaxrowsAsync(values),
            [".quit"] = static (session, values, _) => session.RunExitAsync(values),
            [".exit"] = static (session, values, _) => session.RunExitAsync(values),
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Active canonical script paths.</summary>
    private readonly HashSet<string> _scripts =
#if NET11_0_OR_GREATER
        [with(ShellPaths.Comparer(OperatingSystem.IsWindows()))];
#else
        new(ShellPaths.Comparer(OperatingSystem.IsWindows()));
#endif

    /// <summary>Temporary restore directories exclusively owned by this session.</summary>
    private readonly List<string> _restoreDirectories = [];

    /// <summary>Shell session state or operation.</summary>
    private DatabaseConnection _connection = new(new Database());

    /// <summary>Shell session state or operation.</summary>
    private DatabaseFile? _file;

    /// <summary>Current memory database, when no file is selected.</summary>
    private Database _memory = new();

    /// <summary>Shell session state or operation.</summary>
    private ShellRenderOptions _render = options.Render;

    /// <summary>Shell session state or operation.</summary>
    private StreamWriter? _ownedOutput;

    /// <summary>Shell session state or operation.</summary>
    private string? _once;

    /// <summary>Shell session state or operation.</summary>
    private bool _bail = options.Bail;

    /// <summary>Shell session state or operation.</summary>
    private bool _echo;

    /// <summary>Shell session state or operation.</summary>
    private bool _timer;

    /// <summary>Shell session state or operation.</summary>
    private bool _quit;

    /// <summary>Main interactive prompt.</summary>
    private string _prompt = "reactivedb> ";

    /// <summary>Continuation interactive prompt.</summary>
    private string _continuationPrompt = "   ...> ";

    /// <summary>Shell session state or operation.</summary>
    private string _path = MemoryPath;

    /// <summary>Gets the accumulated process exit code.</summary>
    internal int ExitCode { get; private set; }

    /// <summary>Gets the current borrowed result channel.</summary>
    private TextWriter Output => _ownedOutput ?? output;

    /// <summary>Shell session state or operation.</summary>
    /// <returns>Operation completion.</returns>
    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync().ConfigureAwait(false);
        if (_file is not null)
        {
            await _file.DisposeAsync().ConfigureAwait(false);
        }

        if (_ownedOutput is not null)
        {
            await _ownedOutput.DisposeAsync().ConfigureAwait(false);
        }

        foreach (var directory in _restoreDirectories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Selects an isolated read-only catalog and releases both candidate handles on failure.</summary>
    /// <param name="connection">New session connection.</param>
    /// <param name="file">File to select, or null for an empty memory database.</param>
    /// <param name="token">Opening cancellation.</param>
    /// <returns>Selection completion.</returns>
    internal static async Task SelectReadOnlyAsync(DatabaseConnection connection, DatabaseFile? file, CancellationToken token)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        try
        {
            if (file is null)
            {
                await connection.AttachAsync("shell", new Database(), true, token).ConfigureAwait(false);
            }
            else
            {
                await connection.AttachAsync("shell", file, true, token).ConfigureAwait(false);
            }

            _ = await connection.ExecuteSqlAsync("USE shell", token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            if (file is not null)
            {
                await file.DisposeAsync().ConfigureAwait(false);
            }

            failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
        }

        failure?.Throw();
    }

    /// <summary>Replaces the active connection only after opening its successor.</summary>
    /// <param name="path">Database or script path.</param>
    /// <param name="readOnly">Whether writes must be refused.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Operation completion.</returns>
    /// <exception cref="FileNotFoundException">A read-only database does not exist.</exception>
    internal async Task OpenAsync(string path, bool readOnly, CancellationToken token)
    {
        var memory = new Database { FileTransferRoot = options.TransferFolder };
        DatabaseFile? replacement = null;
        if (path != MemoryPath)
        {
            if (readOnly && !File.Exists(path))
            {
                throw new FileNotFoundException("Read-only database does not exist.", path);
            }

            replacement = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            replacement.FileTransferRoot = options.TransferFolder;
        }

        var connection = readOnly || replacement is null ? new DatabaseConnection(memory) : new DatabaseConnection(replacement);
        if (readOnly)
        {
            await SelectReadOnlyAsync(connection, replacement, token).ConfigureAwait(false);
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
        if (_file is not null)
        {
            await _file.DisposeAsync().ConfigureAwait(false);
        }

        _connection = connection;
        _file = replacement;
        _memory = memory;
        _path = path;
    }

    /// <summary>Shell session state or operation.</summary>
    /// <param name="sql">SQL statement text.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Operation completion.</returns>
    internal async Task ExecuteAsync(string sql, CancellationToken token)
    {
        var watch = Stopwatch.GetTimestamp();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, interrupt is { Interactive: true } ? interrupt.QueryToken : token);
        var results = await ExecuteRowsAsync(sql, linked.Token).ConfigureAwait(false);
        foreach (var result in results)
        {
            await ResultAsync(writer => ShellRenderer.Render(writer, result.Rows, _render)).ConfigureAwait(false);
        }

        if (_timer)
        {
            await diagnostics.WriteLineAsync(($"Elapsed: {Stopwatch.GetElapsedTime(watch).TotalMilliseconds.ToString(CultureInfo.InvariantCulture)} ms").AsMemory(), token).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the diagnostic bundle of the current database.</summary>
    /// <param name="path">New file for the bundle.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task WriteDiagnosticsAsync(string path, CancellationToken token) => ShellDiagnostics.WriteAsync(_file?.Current ?? _memory.Current, path, token);

    /// <summary>Shell session state or operation.</summary>
    /// <param name="path">Database or script path.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Operation completion.</returns>
    /// <exception cref="IOException">A script cycle or depth limit was reached.</exception>
    internal async Task ReadFileAsync(string path, CancellationToken token)
    {
        path = System.IO.Path.GetFullPath(path);
        if (_scripts.Count >= MaximumReadDepth || !_scripts.Add(path))
        {
            throw new IOException("Script nesting limit or canonical-path cycle.");
        }

        try
        {
            using var reader = File.OpenText(path);
            await ReadAsync(reader, token).ConfigureAwait(false);
        }
        finally
        {
            _ = _scripts.Remove(path);
        }
    }

    /// <summary>Shell session state or operation.</summary>
    /// <param name="reader">Script input channel.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Operation completion.</returns>
    internal async Task ReadAsync(TextReader reader, CancellationToken token)
    {
        var pending = new StringBuilder();
        while (!_quit)
        {
            try
            {
                var line = await ReadLineAsync(reader, pending.Length != 0, token).ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                token.ThrowIfCancellationRequested();
                await ProcessLineAsync(pending, line, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (interrupt is { Interactive: true } && !token.IsCancellationRequested)
            {
                _ = pending.Clear();
                await diagnostics.WriteLineAsync("Query interrupted.".AsMemory(), token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                ExitCode = 1;
                await diagnostics.WriteLineAsync((error.Message).AsMemory(), token).ConfigureAwait(false);
                if (_bail)
                {
                    return;
                }
            }
        }

        if (_quit || ShellInput.IsTrivia(pending.ToString()))
        {
            return;
        }

        ExitCode = 1;
        await diagnostics.WriteLineAsync("Unfinished SQL at end of input; expected a statement terminator.".AsMemory(), token).ConfigureAwait(false);
    }

    /// <summary>Routes connection attachment commands through their dedicated executor.</summary>
    /// <param name="sql">Complete SQL input.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Result-producing statements in execution order.</returns>
    private async ValueTask<IReadOnlyList<SqlScriptResult>> ExecuteRowsAsync(string sql, CancellationToken token)
    {
        if (IsAttachment(sql))
        {
            _ = await _connection.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
            return [];
        }

        return await _connection.ExecuteScriptAsync(sql, token).ConfigureAwait(false);
    }

    /// <summary>Displays a terminal prompt before reading the next line.</summary>
    /// <param name="reader">Borrowed script input.</param>
    /// <param name="continuation">Whether a SQL statement is unfinished.</param>
    /// <param name="token">Input cancellation.</param>
    /// <returns>The next input line, or null at EOF.</returns>
    private async ValueTask<string?> ReadLineAsync(TextReader reader, bool continuation, CancellationToken token)
    {
        if (interrupt is { Interactive: true })
        {
            await diagnostics.WriteAsync((continuation ? _continuationPrompt : _prompt).AsMemory(), token).ConfigureAwait(false);
        }

        return await reader.ReadLineAsync(token).ConfigureAwait(false);
    }

    /// <summary>Frames one input line without recognizing commands inside unfinished SQL.</summary>
    /// <param name="pending">Buffered SQL.</param>
    /// <param name="line">Input line.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Line completion.</returns>
    private async Task ProcessLineAsync(StringBuilder pending, string line, CancellationToken token)
    {
        if (_echo)
        {
            await diagnostics.WriteLineAsync((line).AsMemory(), token).ConfigureAwait(false);
        }

        if (pending.Length == 0 && line.TrimStart().StartsWith('.'))
        {
            await CommandAsync(ShellInput.Tokenize(line), token).ConfigureAwait(false);
            return;
        }

        _ = pending.AppendLine(line);
        var text = pending.ToString();
        if (ShellInput.IsTrivia(text))
        {
            _ = pending.Clear();
            return;
        }

        var length = ShellInput.CompleteLength(text);
        if (length == 0)
        {
            return;
        }

        _ = pending.Remove(0, length);
        if (ShellInput.IsTrivia(pending.ToString()))
        {
            _ = pending.Clear();
        }

        await ExecuteAsync(text[..length], token).ConfigureAwait(false);
    }

    /// <summary>Shell session state or operation.</summary>
    /// <param name="args">Decoded dot-command arguments.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Operation completion.</returns>
    /// <exception cref="FormatException">The command is unknown.</exception>
    private Task CommandAsync(IReadOnlyList<string> args, CancellationToken token)
    {
        var values = new string[args.Count - 1];
        for (var index = 1; index < args.Count; index++)
        {
            values[index - 1] = args[index];
        }

        return Commands.TryGetValue(args[0], out var command)
            ? command(this, values, token)
            : throw new FormatException($"Unknown command: {args[0]}");
    }

    /// <summary>Consumes the next result destination before opening or writing it.</summary>
    /// <param name="render">Writes one complete result.</param>
    /// <returns>Output completion.</returns>
    private async Task ResultAsync(Action<TextWriter> render)
    {
        var once = _once;
        _once = null;
        if (once is null || once == "stdout")
        {
            render(once is null ? Output : output);
        }
        else
        {
            await using var writer = new StreamWriter(once, false, new UTF8Encoding(false));
            render(writer);
        }
    }
}
