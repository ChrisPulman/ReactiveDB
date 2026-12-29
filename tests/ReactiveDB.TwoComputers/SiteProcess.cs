// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace ReactiveDB.TwoComputers;

/// <summary>One command of the FactorySites sample in its own process.</summary>
internal sealed class SiteProcess : IAsyncDisposable
{
    /// <summary>Longest wait for one expected line or for the end of the process.</summary>
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Longest wait for a process that was ended by force.</summary>
    private static readonly TimeSpan KillTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Site name for messages.</summary>
    private readonly string _name;

    /// <summary>Running sample.</summary>
    private readonly Process _process;

    /// <summary>Keeps the child reachable if case cleanup stalls.</summary>
    private readonly CaseProcesses _owner;

    /// <summary>Committed rows and command results.</summary>
    private readonly Channel<string> _output = Channel.CreateUnbounded<string>();

    /// <summary>Connection states and errors.</summary>
    private readonly Channel<string> _errors = Channel.CreateUnbounded<string>();

    /// <summary>Everything the process printed, for the message of a failure.</summary>
    private readonly StringBuilder _log = new();

    /// <summary>Protects the log, which both streams write.</summary>
    private readonly Lock _sync = new();

    /// <summary>Reads both streams until the process closes them.</summary>
    private readonly Task _pumps;

    /// <summary>Initializes a new instance of the <see cref="SiteProcess"/> class.</summary>
    /// <param name="name">Site name.</param>
    /// <param name="process">Started process.</param>
    /// <param name="owner">Case process owner.</param>
    private SiteProcess(string name, Process process, CaseProcesses owner)
    {
        _name = name;
        _process = process;
        _owner = owner;
        _pumps = Task.WhenAll(PumpAsync(process.StandardOutput, _output.Writer), PumpAsync(process.StandardError, _errors.Writer));
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        try
        {
            _owner.Kill(_process);

            await _process.WaitForExitAsync().WaitAsync(KillTimeout);
            await _pumps.WaitAsync(KillTimeout);
        }
        finally
        {
            _owner.Release(_process);
        }
    }

    /// <summary>Starts the matching sample beside this process. The password reaches only the environment of the child.</summary>
    /// <param name="owner">Case process owner.</param>
    /// <param name="role">Site name.</param>
    /// <param name="password">Password of the site's private keys.</param>
    /// <param name="arguments">Sample arguments.</param>
    /// <returns>The running process.</returns>
    internal static SiteProcess Start(CaseProcesses owner, string role, string password, params ReadOnlySpan<string> arguments)
    {
        var managed = RuntimeFeature.IsDynamicCodeSupported;
        var executable = managed
            ? Environment.ProcessPath!
            : Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "FactorySites.exe" : "FactorySites");
        var start = new ProcessStartInfo(executable) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (managed)
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "FactorySites.dll"));
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[$"FACTORY_{role.ToUpperInvariant()}_PASSWORD"] = password;
        return new(role, owner.Start(start), owner);
    }

    /// <summary>Waits for the end of the process and checks its exit code.</summary>
    /// <param name="exitCode">Required exit code.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Everything the process printed.</returns>
    /// <exception cref="InvalidOperationException">The process ended with another code.</exception>
    /// <exception cref="TimeoutException">The process did not end in time.</exception>
    internal async Task<string> ExitAsync(int exitCode, CancellationToken token)
    {
        int actual;
        try
        {
#if NET11_0_OR_GREATER
            var status = await _process.WaitForExitStatusAsync(token).WaitAsync(StepTimeout, token);
            actual = status.Signal is null && !status.Canceled ? status.ExitCode : -1;
#else
            await _process.WaitForExitAsync(token).WaitAsync(StepTimeout, token);
            actual = _process.ExitCode;
#endif
            await _pumps.WaitAsync(StepTimeout, token);
        }
        catch (TimeoutException error)
        {
            throw new TimeoutException($"{_name} did not end within {StepTimeout.TotalSeconds} s. {Log()}", error);
        }

        return actual == exitCode
            ? Log()
            : throw new InvalidOperationException($"{_name} ended with exit code {actual}, expected {exitCode}. {Log()}");
    }

    /// <summary>Enters an operator command at the prompt of the site.</summary>
    /// <param name="command">Operator command.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the command was written.</returns>
    internal async Task EnterAsync(string command, CancellationToken token)
    {
        await _process.StandardInput.WriteLineAsync(command.AsMemory(), token);
        await _process.StandardInput.FlushAsync(token);
    }

    /// <summary>Waits until the site prints a committed row.</summary>
    /// <param name="line">Complete expected line.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the line arrived.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task RowAsync(string line, CancellationToken token) => WaitAsync(_output.Reader, line, token);

    /// <summary>Waits until the site reports a connection state.</summary>
    /// <param name="line">Complete expected line.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the line arrived.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task StatusAsync(string line, CancellationToken token) => WaitAsync(_errors.Reader, line, token);

    /// <summary>Reads lines in order until the expected one arrives.</summary>
    /// <param name="lines">Lines of one stream.</param>
    /// <param name="expected">Complete expected line.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>Completion after the line arrived.</returns>
    /// <exception cref="InvalidOperationException">The process ended first.</exception>
    /// <exception cref="TimeoutException">The line did not arrive in time.</exception>
    private async Task WaitAsync(ChannelReader<string> lines, string expected, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(StepTimeout);
        try
        {
            while (await lines.ReadAsync(deadline.Token) != expected)
            {
                // Earlier rows and states are expected.
            }
        }
        catch (ChannelClosedException error)
        {
            throw new InvalidOperationException($"{_name} ended before it printed '{expected}'. {Log()}", error);
        }
        catch (OperationCanceledException error) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"{_name} did not print '{expected}' within {StepTimeout.TotalSeconds} s. {Log()}", error);
        }
    }

    /// <summary>Copies one stream into its channel and the log.</summary>
    /// <param name="reader">Process stream.</param>
    /// <param name="writer">Destination.</param>
    /// <returns>Completion at the end of the stream.</returns>
    private async Task PumpAsync(StreamReader reader, ChannelWriter<string> writer)
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                lock (_sync)
                {
                    _ = _log.Append(line).Append(" / ");
                }

                _ = writer.TryWrite(line);
            }
        }
        finally
        {
            _ = writer.TryComplete();
        }
    }

    /// <summary>Copies the printed lines.</summary>
    /// <returns>The lines so far.</returns>
    private string Log()
    {
        lock (_sync)
        {
            return $"Output: {_log}";
        }
    }
}
