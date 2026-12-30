// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace ReactiveDB.TwoComputers;

/// <summary>Starts the host, checker or local identity generator.</summary>
internal static class Program
{
    /// <summary>Safe report text for a rejected same-computer run.</summary>
    private const string SameComputerError = "Both ends report the same machine name. Enable --same-computer only for development.";

    /// <summary>Safe report text when either participant cannot finish cleanup.</summary>
    private const string CleanupError = "A participant could not finish case cleanup. The run ended.";

    /// <summary>Safe report text when a requested case result cannot be exchanged.</summary>
    private const string ExchangeError = "The case result exchange failed.";

    /// <summary>Time allowed to open and initialize a coordination connection.</summary>
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Default case time limit.</summary>
    private static readonly TimeSpan DefaultCaseTimeout = TimeSpan.FromSeconds(45);

    /// <summary>Time reserved for disposal after a case deadline.</summary>
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(25);

    /// <summary>Bounds both the case and its cleanup, with a separate allowance for disposal.</summary>
    /// <param name="name">Case name.</param>
    /// <param name="run">Operation that owns and releases all case resources.</param>
    /// <param name="processes">Child processes owned by this case.</param>
    /// <param name="cleanupTimeout">Maximum time to wait after cancellation.</param>
    /// <param name="time">Clock for the cleanup budget.</param>
    /// <param name="token">Case deadline, also passed to the operation.</param>
    /// <returns>The outcome or a terminal cleanup failure.</returns>
    internal static async Task<CaseResult> RunWithDeadlineAsync(
        string name,
        Func<Task<CaseResult>> run,
        CaseProcesses processes,
        TimeSpan cleanupTimeout,
        TimeProvider time,
        CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        var running = Task.Run(run);
        CaseResult result;
        try
        {
            result = await running.WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            try
            {
                _ = await Task.WhenAny(running).WaitAsync(cleanupTimeout, time, CancellationToken.None).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return await AbortCaseAsync(name, started, processes, "Case cleanup deadline elapsed.").ConfigureAwait(false);
            }

            result = new(name, CaseResult.Failed, Stopwatch.GetElapsedTime(started).TotalMilliseconds, "Case deadline elapsed.", []);
        }

        return processes.HasChildren
            ? await AbortCaseAsync(name, started, processes, "Case cleanup left a child process.").ConfigureAwait(false)
            : result;
    }

    /// <summary>Terminates tracked children and reports a terminal cleanup failure.</summary>
    /// <param name="name">Case name.</param>
    /// <param name="started">Timestamp at which the case started.</param>
    /// <param name="processes">Child processes owned by this case.</param>
    /// <param name="evidence">Safe description of the failure.</param>
    /// <returns>The failed result that ends the run.</returns>
    private static async Task<CaseResult> AbortCaseAsync(string name, long started, CaseProcesses processes, string evidence)
    {
        foreach (var error in processes.Stop())
        {
            await Console.Error.WriteLineAsync(error.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        return new(name, CaseResult.Failed, Stopwatch.GetElapsedTime(started).TotalMilliseconds, evidence, []) { AbortRun = true };
    }

    /// <summary>Dispatches the requested console command.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentException">Both participants supplied the same identity.</exception>
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args is ["identity", var directory, var dnsName])
            {
                await Console.Out.WriteLineAsync(Certificates.Create(directory, dnsName, TimeProvider.System)).ConfigureAwait(false);
                return 0;
            }

            var settings = Settings.Parse(args);
            using var local = Certificates.Load(settings.Directory);
            using var peer = Certificates.Parse(settings.Peer);

            if (local.PublicLine == peer.PublicLine)
            {
                throw new ArgumentException("Generate separate identities for the two processes.");
            }

            var cases = new List<AcceptanceCase>();
            LinkCases.Register(cases);
            StorageCases.Register(cases);
            DesktopCases.Register(cases);
            FactoryCase.Register(cases);
            MeasurementCase.Register(cases);

            return settings.IsHost
                ? await HostAsync(settings, local, peer, cases).ConfigureAwait(false)
                : await CheckAsync(settings, local, peer, cases, TimeProvider.System).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            await Console.Error.WriteLineAsync(error.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Waits for the peer and runs the requested cases in sequence.</summary>
    /// <param name="settings">Validated command options.</param>
    /// <param name="local">Local TLS identities.</param>
    /// <param name="peer">Trusted peer certificates.</param>
    /// <param name="cases">Acceptance case list.</param>
    /// <returns>The host outcome.</returns>
    /// <exception cref="InvalidDataException">The checker requested an unexpected case.</exception>
    private static async Task<int> HostAsync(Settings settings, Certificates local, Certificates peer, List<AcceptanceCase> cases)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(settings.Minutes));
        var listener = new TcpListener(settings.BindAddress, settings.Port);
        var workDirectory = CreateWorkDirectory();

        try
        {
            listener.Start();
            var ports = $"case port {settings.Port + 1}, factory port on the checker {settings.Port + CaseContext.SitePortOffset}";
            await Console.Out.WriteLineAsync($"Waiting for the peer on {listener.LocalEndpoint} ({ports}).").ConfigureAwait(false);
            await using var session = await ControlChannel.AcceptAsync(listener, local, peer, deadline.Token).ConfigureAwait(false);
            var checker = await session.ReceiveAsync<Participant>(deadline.Token).ConfigureAwait(false);
            var host = Participant.Capture(session);
            await session.SendAsync(host, deadline.Token).ConfigureAwait(false);
            var next = 0;
            var passed = true;

            while (true)
            {
                var name = await session.ReceiveAsync<string>(deadline.Token).ConfigureAwait(false);
                if (name is "end" or "abort")
                {
                    return name == "end" && passed && next == cases.Count ? 0 : 1;
                }

                if (next >= cases.Count || !string.Equals(cases[next].Name, name, StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Unexpected case {name} from {checker.Machine}.");
                }

                var entry = cases[next];
                next++;
                using var caseDeadline = StartCase(entry, deadline.Token);
                var result = await RunAsync(entry, settings, local, peer, workDirectory, listener, caseDeadline.Token).ConfigureAwait(false);
                await session.SendAsync(result, deadline.Token).ConfigureAwait(false);
                await PrintAsync(result).ConfigureAwait(false);
                passed &= result.Status == CaseResult.Passed;
                if (result.AbortRun)
                {
                    return 1;
                }
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            await Console.Out.WriteLineAsync("Host time limit reached.").ConfigureAwait(false);
            return 1;
        }
        finally
        {
            listener.Dispose();
        }
    }

    /// <summary>Runs the checker scenarios and emits the evidence files.</summary>
    /// <param name="settings">Validated command options.</param>
    /// <param name="local">Local TLS identities.</param>
    /// <param name="peer">Trusted peer certificates.</param>
    /// <param name="cases">Acceptance case list.</param>
    /// <param name="time">Clock used for this operation.</param>
    /// <returns>The checker outcome.</returns>
    private static async Task<int> CheckAsync(Settings settings, Certificates local, Certificates peer, List<AcceptanceCase> cases, TimeProvider time)
    {
        var report = new AcceptanceReport(time.GetUtcNow(), settings.SameComputer);
        Task<ControlChannel> Open(CancellationToken token) => ControlChannel.ConnectAsync(settings.HostName, settings.Port, local, peer, token);

        try
        {
            var workDirectory = CreateWorkDirectory();
            using var connectDeadline = new CancellationTokenSource(ConnectionTimeout);
            await using var session = await Open(connectDeadline.Token).ConfigureAwait(false);
            report.Checker = Participant.Capture(session);
            await session.SendAsync(report.Checker, connectDeadline.Token).ConfigureAwait(false);
            report.Host = await session.ReceiveAsync<Participant>(connectDeadline.Token).ConfigureAwait(false);

            if (report.IsSameComputer && !settings.SameComputer)
            {
                report.Error = SameComputerError;
                await session.SendAsync("end", connectDeadline.Token).ConfigureAwait(false);
            }
            else
            {
                await CheckCasesAsync(cases, settings, (local, peer), workDirectory, session, report).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            report.Error ??= $"The run stopped ({error.GetType().Name}).";
            await Console.Error.WriteLineAsync(error.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        if (report.Error is { } reason)
        {
            for (var index = report.Cases.Count; index < cases.Count; index++)
            {
                var result = new CaseResult(cases[index].Name, CaseResult.NotRun, 0, reason, []);
                report.Cases.Add(result);
                await PrintAsync(result).ConfigureAwait(false);
            }
        }

        await report.WriteAsync(settings.ReportPath).ConfigureAwait(false);
        return report.Succeeded(cases.Count) ? 0 : 1;
    }

    /// <summary>Runs each case on both endpoints and records the outcome before advancing.</summary>
    /// <param name="cases">Registered cases in execution order.</param>
    /// <param name="settings">Checker command options.</param>
    /// <param name="identity">Local and trusted peer certificates.</param>
    /// <param name="workDirectory">Local artifact directory.</param>
    /// <param name="session">Authenticated control session.</param>
    /// <param name="report">Checker evidence.</param>
    /// <returns>Completion of the case sequence.</returns>
    private static async Task CheckCasesAsync(
        List<AcceptanceCase> cases,
        Settings settings,
        (Certificates Local, Certificates Peer) identity,
        string workDirectory,
        ControlChannel session,
        AcceptanceReport report)
    {
        foreach (var entry in cases)
        {
            using var exchangeDeadline = new CancellationTokenSource((entry.Timeout ?? DefaultCaseTimeout) + CleanupTimeout + ConnectionTimeout);
            await session.SendAsync(entry.Name, exchangeDeadline.Token).ConfigureAwait(false);
            using var deadline = StartCase(entry, CancellationToken.None);
            var localRun = RunAsync(entry, settings, identity.Local, identity.Peer, workDirectory, null, deadline.Token);
            var (result, stopReason) = await ExchangeResultAsync(entry.Name, localRun, session, exchangeDeadline.Token).ConfigureAwait(false);
            report.Cases.Add(result);
            await PrintAsync(result).ConfigureAwait(false);
            if (stopReason is null)
            {
                continue;
            }

            report.Error = stopReason;
            return;
        }

        using var finish = new CancellationTokenSource(ConnectionTimeout);
        await session.SendAsync(report.Succeeded(cases.Count) ? "end" : "abort", finish.Token).ConfigureAwait(false);
    }

    /// <summary>Waits for both participants, even if the host's result cannot be received.</summary>
    /// <param name="name">Case name.</param>
    /// <param name="localRun">Checker case task.</param>
    /// <param name="session">Authenticated control session.</param>
    /// <param name="token">Exchange deadline.</param>
    /// <returns>The combined case result and any reason to end the run.</returns>
    private static async Task<(CaseResult Result, string? StopReason)> ExchangeResultAsync(
        string name,
        Task<CaseResult> localRun,
        ControlChannel session,
        CancellationToken token)
    {
        try
        {
            var remoteRun = session.ReceiveAsync<CaseResult>(token);
            await Task.WhenAll(localRun, remoteRun).ConfigureAwait(false);
            var result = CaseResult.Combine(await localRun.ConfigureAwait(false), await remoteRun.ConfigureAwait(false));
            return (result, result.AbortRun ? CleanupError : null);
        }
        catch (Exception error)
        {
            await Console.Error.WriteLineAsync(error.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            var reason = localRun.IsCompletedSuccessfully && (await localRun.ConfigureAwait(false)).AbortRun ? CleanupError : ExchangeError;
            return (new(name, CaseResult.Failed, 0, reason, []) { AbortRun = true }, reason);
        }
    }

    /// <summary>Runs the entire case within its deadline, including channel disposal.</summary>
    /// <param name="entry">Case to execute.</param>
    /// <param name="settings">Validated command options.</param>
    /// <param name="local">Local TLS identities.</param>
    /// <param name="peer">Trusted peer certificates.</param>
    /// <param name="workDirectory">Local artifact directory.</param>
    /// <param name="listener">Host control listener, or null for the checker.</param>
    /// <param name="token">Case deadline.</param>
    /// <returns>The participant case result.</returns>
    private static Task<CaseResult> RunAsync(
        AcceptanceCase entry,
        Settings settings,
        Certificates local,
        Certificates peer,
        string workDirectory,
        TcpListener? listener,
        CancellationToken token)
    {
        var processes = new CaseProcesses();
        return RunWithDeadlineAsync(entry.Name, () => RunCaseAsync(entry, settings, (local, peer), workDirectory, listener, processes, token), processes, CleanupTimeout, TimeProvider.System, token);
    }

    /// <summary>Runs one participant's case on its own authenticated channel.</summary>
    /// <param name="entry">Case to execute.</param>
    /// <param name="settings">Validated command options.</param>
    /// <param name="identity">Local and trusted peer certificates.</param>
    /// <param name="workDirectory">Local artifact directory.</param>
    /// <param name="listener">Host control listener, or null for the checker.</param>
    /// <param name="processes">Child processes owned by this case.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The participant case result.</returns>
    /// <exception cref="InvalidDataException">The case channel identified an unexpected case.</exception>
    private static async Task<CaseResult> RunCaseAsync(
        AcceptanceCase entry,
        Settings settings,
        (Certificates Local, Certificates Peer) identity,
        string workDirectory,
        TcpListener? listener,
        CaseProcesses processes,
        CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        var status = CaseResult.Passed;
        string evidence;
        Dictionary<string, double> measurements = [];

        try
        {
            token.ThrowIfCancellationRequested();
            await using var channel = listener is null
                ? await ControlChannel.ConnectAsync(settings.HostName, settings.Port, identity.Local, identity.Peer, token).ConfigureAwait(false)
                : await ControlChannel.AcceptAsync(listener, identity.Local, identity.Peer, token).ConfigureAwait(false);

            if (settings.IsHost)
            {
                var name = await channel.ReceiveAsync<string>(token).ConfigureAwait(false);

                if (!string.Equals(name, entry.Name, StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Expected case {entry.Name}, received {name}.");
                }
            }
            else
            {
                await channel.SendAsync(entry.Name, token).ConfigureAwait(false);
            }

            var context = new CaseContext(settings, workDirectory, identity.Local, identity.Peer, channel, processes);
            measurements = context.Measurements;
            var action = settings.IsHost ? entry.Host : entry.Check;
            evidence = await action(context, token).ConfigureAwait(false);
        }
        catch (CaseNotRunException error)
        {
            status = CaseResult.NotRun;
            evidence = "The participant could not run the case.";
            await Console.Error.WriteLineAsync(error.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            status = CaseResult.Failed;
            evidence = token.IsCancellationRequested ? "Case deadline elapsed." : $"The case failed ({error.GetType().Name}).";
            await Console.Error.WriteLineAsync(error.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        return new(entry.Name, status, Stopwatch.GetElapsedTime(started).TotalMilliseconds, evidence, measurements);
    }

    /// <summary>Creates the deadline for a single participant's case.</summary>
    /// <param name="entry">Case to execute.</param>
    /// <param name="stop">Cancellation for the operation.</param>
    /// <returns>The linked deadline.</returns>
    private static CancellationTokenSource StartCase(AcceptanceCase entry, CancellationToken stop)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(entry.Timeout ?? DefaultCaseTimeout);
        return deadline;
    }

    /// <summary>Creates a unique local directory for this process's database artifacts.</summary>
    /// <returns>The absolute run directory path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string CreateWorkDirectory() => Directory.CreateDirectory(
        Path.Combine("artifacts", "two-computers", Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture))).FullName;

    /// <summary>Prints one result without allowing embedded newlines.</summary>
    /// <param name="result">Case result to print.</param>
    /// <returns>A task that completes after printing the result.</returns>
    private static Task PrintAsync(CaseResult result)
    {
        var evidence = AcceptanceReport.OneLine(result.Evidence);
        var line = string.Create(CultureInfo.InvariantCulture, $"{result.Name}: {result.Status} ({result.DurationMs:F1} ms) {evidence}");
        return Console.Out.WriteLineAsync(line);
    }
}
