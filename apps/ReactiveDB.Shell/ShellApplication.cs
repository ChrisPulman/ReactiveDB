// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Shell;

/// <summary>Stream-based command-line entry point, usable without a terminal.</summary>
public static class ShellApplication
{
    /// <summary>Invocation failure exit code.</summary>
    private const int InvocationFailure = 2;

    /// <summary>Interrupt exit code.</summary>
    private const int Interrupted = 130;

    /// <summary>Runs a shell. Invocation errors return 2; execution errors return 1; cancellation returns 130.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="input">Batch input.</param>
    /// <param name="output">Result output.</param>
    /// <param name="diagnostics">Errors and command diagnostics.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Process exit code.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<int> RunAsync(IReadOnlyList<string> args, TextReader input, TextWriter output, TextWriter diagnostics, CancellationToken cancellationToken) =>
        RunAsync(args, input, output, diagnostics, null, cancellationToken);

    /// <summary>Runs an invocation with terminal interrupt handling.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="input">Statement source.</param>
    /// <param name="output">Result stream.</param>
    /// <param name="diagnostics">Diagnostic stream.</param>
    /// <param name="interrupt">Optional terminal controller.</param>
    /// <param name="cancellationToken">Batch lifetime.</param>
    /// <returns>Exit status.</returns>
    public static async Task<int> RunAsync(IReadOnlyList<string> args, TextReader input, TextWriter output, TextWriter diagnostics, ShellInterrupt? interrupt, CancellationToken cancellationToken)
    {
        var options = new ShellOptions();
        try
        {
            options.Parse(args);
        }
        catch (ArgumentException error)
        {
            await diagnostics.WriteLineAsync(error.Message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return InvocationFailure;
        }

        if (options.Help || options.Version)
        {
            var description = options.Version
                ? "ReactiveDB shell 1"
                : "Usage: reactivedb [OPTIONS] [DATABASE|:memory:] [SQL]\n"
                + "-help -version -readonly -init FILE -no-init -csv -json -header -noheader "
                + "-separator TEXT -nullvalue TEXT -bail -allow-env NAME -allow-files FOLDER -diagnostics FILE";
            await diagnostics.WriteLineAsync(description.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        int exitCode;
        try
        {
            using var environment = SqlShellEnvironment.Enable(options.Environment);
            await using var session = new ShellSession(output, diagnostics, options, interrupt);
            await session.OpenAsync(options.Path, options.ReadOnly, cancellationToken).ConfigureAwait(false);
            var startup = options.NoInit ? null : InitializationFile(options.Init, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (startup is not null)
            {
                await session.ReadFileAsync(startup, cancellationToken).ConfigureAwait(false);
            }

            if (options.Sql is not null)
            {
                await session.ExecuteAsync(options.Sql, cancellationToken).ConfigureAwait(false);
            }
            else if (options.Diagnostics is null)
            {
                await session.ReadAsync(input, cancellationToken).ConfigureAwait(false);
            }

            if (options.Diagnostics is not null)
            {
                await session.WriteDiagnosticsAsync(options.Diagnostics, cancellationToken).ConfigureAwait(false);
            }

            exitCode = session.ExitCode;
        }
        catch (OperationCanceledException)
        {
            return Interrupted;
        }
        catch (Exception error)
        {
            await diagnostics.WriteLineAsync(error.Message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 1;
        }

        return exitCode;
    }

    /// <summary>Finds an optional startup script while preserving missing explicit paths for error reporting.</summary>
    /// <param name="requested">Explicit script.</param>
    /// <param name="home">Profile directory.</param>
    /// <returns>Startup file, if selected.</returns>
    internal static string? InitializationFile(string? requested, string home)
    {
        var path = requested ?? Path.Combine(home, ".reactivedbrc");
        return requested is not null || File.Exists(path) ? path : null;
    }
}
