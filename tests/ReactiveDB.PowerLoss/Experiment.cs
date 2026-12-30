// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.PowerLoss;

/// <summary>Records a guest workload over NBD, cuts power, and checks every generated crash state in a second guest.</summary>
/// <param name="options">Experiment settings.</param>
internal sealed class Experiment(ExperimentOptions options)
{
    /// <summary>Bytes in one MiB.</summary>
    private const long MiB = 1024 * 1024;

    /// <summary>The ext4 test disk size.</summary>
    private const long Ext4Size = 128 * MiB;

    /// <summary>XFS test disk size; XFS needs at least 300 MiB.</summary>
    private const long XfsSize = 320 * MiB;

    /// <summary>QEMU drive option.</summary>
    private const string Drive = "-drive";

    /// <summary>QEMU device option.</summary>
    private const string Device = "-device";

    /// <summary>QEMU character device option.</summary>
    private const string Chardev = "-chardev";

    /// <summary>Guest acknowledgement record prefix.</summary>
    private const string Acknowledgement = "ACK ";

    /// <summary>Before rotation event.</summary>
    private const string Before = "BEFORE";

    /// <summary>Pending rotation event.</summary>
    private const string Pending = "PENDING";

    /// <summary>Rotating rotation event.</summary>
    private const string Rotating = "ROTATING";

    /// <summary>Rotated rotation event.</summary>
    private const string Rotated = "ROTATED";

    /// <summary>Prefix of an acknowledged backup.</summary>
    private const string Backup = "BACKUP ";

    /// <summary>Prefix of an acknowledged restore.</summary>
    private const string Restore = "RESTORE ";

    /// <summary>Failed states listed in the summary.</summary>
    private const int ReportedFailures = 20;

    /// <summary>Time allowed for boot plus the workload.</summary>
    private static readonly TimeSpan WorkloadTimeout = TimeSpan.FromMinutes(15);

    /// <summary>Time allowed for the checker to boot.</summary>
    private static readonly TimeSpan BootTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Time allowed for one crash state.</summary>
    private static readonly TimeSpan StateTimeout = TimeSpan.FromMinutes(3);

    /// <summary>Time for the NBD server to drain bytes QEMU sent before it died.</summary>
    private static readonly TimeSpan Drain = TimeSpan.FromSeconds(2);

    /// <summary>Guest kernel and tool versions reported by the checker.</summary>
    private string _guestVersions = string.Empty;

    /// <summary>Gets the guest recording command suffix.</summary>
    private string Profile => options.Profile.Length == 0 ? string.Empty : $"-{options.Profile}";

    /// <summary>Gets the record that triggers a non-random cut.</summary>
    private string CutRecord => options.Profile switch
    {
        "before" => Before,
        "during" => Pending,
        "after" => Rotated,
        _ => "DONE",
    };

    /// <summary>Gets the recovery command suffix.</summary>
    private string Checker => options.Profile is "" or "paged" ? Profile : "-encrypted";

    /// <summary>Runs the experiment and writes requests, acknowledgements, results and a summary.</summary>
    /// <param name="cancellationToken">Cancels the experiment.</param>
    /// <returns>Whether every crash state passed.</returns>
    internal async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(options.Work);
        var disk = Path.Combine(options.Work, "disk.raw");
        var size = options.FileSystem == "xfs" ? XfsSize : Ext4Size;
        await GuestSeed.FormatAsync(disk, options.FileSystem, size, cancellationToken).ConfigureAwait(false);
        using var image = File.OpenHandle(disk);
        using var log = new WriteLog(Path.Combine(options.Work, "log.data"));
        await using var nbd = new NbdServer();
        nbd.Add("live", new(image, size, log, recording: true));
        var cut = await RecordAsync(nbd.Port, log, cancellationToken).ConfigureAwait(false);
        await Task.Delay(Drain, cancellationToken).ConfigureAwait(false);
        nbd.Remove("live");
        log.Save(options.Work);
        var entries = log.Entries;
        var states = CrashStateGenerator.Generate(entries, options.Subsets, options.Seed);
        var results = await CheckAsync(nbd, image, size, log, states, cancellationToken).ConfigureAwait(false);
        var failures = nbd.Failures.ToArray();
        if (nbd.AbruptDisconnects > 1)
        {
            failures = [.. failures, $"{nbd.AbruptDisconnects} connections ended without NBD_CMD_DISC; only the power cut may"];
        }

        await WriteReportAsync(entries, log.Events, results, cut, failures, cancellationToken).ConfigureAwait(false);
        return failures.Length == 0 && results.TrueForAll(static result => result.Passed);
    }

    /// <summary>Parses <c>key=value</c> fields from a guest report.</summary>
    /// <param name="report">Guest report.</param>
    /// <returns>Fields by key.</returns>
    private static Dictionary<string, string> Fields(string report)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in report.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = field.IndexOf('=', StringComparison.Ordinal);
            if (split > 0)
            {
                fields[field[..split]] = field[(split + 1)..];
            }
        }

        return fields;
    }

    /// <summary>Finds the highest acknowledged version received no later than a log position.</summary>
    /// <param name="events">Guest events.</param>
    /// <param name="cut">Crash position.</param>
    /// <returns>The version, or -1 when nothing was acknowledged.</returns>
    private static long RequiredVersion(IReadOnlyList<GuestEvent> events, int cut)
    {
        var required = -1L;
        foreach (var item in events)
        {
            if (item.Position <= cut && item.Line.StartsWith(Acknowledgement, StringComparison.Ordinal))
            {
                required = Math.Max(required, long.Parse(item.Line.Split(' ')[1], CultureInfo.InvariantCulture));
            }
        }

        return required;
    }

    /// <summary>Counts requests of one kind.</summary>
    /// <param name="entries">Requests.</param>
    /// <param name="kind">Kind, or null to count FUA writes.</param>
    /// <returns>The count.</returns>
    private static int Count(IReadOnlyList<LogEntry> entries, LogKind? kind)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            var matches = kind is null ? entry.Fua : entry.Kind == kind;
            count += matches ? 1 : 0;
        }

        return count;
    }

    /// <summary>Counts guest records with a prefix.</summary>
    /// <param name="events">Guest events.</param>
    /// <param name="prefix">Record prefix.</param>
    /// <returns>The count.</returns>
    private static int Count(IReadOnlyList<GuestEvent> events, string prefix)
    {
        var count = 0;
        foreach (var item in events)
        {
            count += item.Line.StartsWith(prefix, StringComparison.Ordinal) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Applies the ReactiveDB durability contract to a guest report.</summary>
    /// <param name="report">Guest report.</param>
    /// <param name="required">Highest acknowledged version, or -1.</param>
    /// <returns>Whether the crash state is acceptable.</returns>
    private static bool Judge(string report, long required)
    {
        var fields = Fields(report);
        string Field(string key) => fields.GetValueOrDefault(key, "missing");
        var clean = Field("mount") == "0" && Field("fsck") == "0" && Field("prefix") == "ok";
        var open = Field("open");
        var absent = open == "absent" && required < 0;
        var recovered = open == "ok" && Field("integrity") == "ok"
            && long.TryParse(Field("version"), CultureInfo.InvariantCulture, out var version) && version >= required;
        return clean && (absent || recovered);
    }

    /// <summary>Only the new envelope can report a pending data-key rewrite.</summary>
    /// <param name="phase">Last observed rotation marker.</param>
    /// <param name="key">Sole working key.</param>
    /// <param name="pending">Reported pending flag.</param>
    /// <returns>Whether the key and pending flag fit the observed phase.</returns>
    private static bool ValidKey(string phase, string? key, string? pending) => (key, pending) switch
    {
        ("old", "False") => phase is Before or Rotating,
        ("new", "True") => phase is Rotating or Pending,
        ("new", "False") => phase is Rotating or Rotated,
        _ => false,
    };

    /// <summary>Requires every copy present to be valid and every acknowledged backup and restore to be present.</summary>
    /// <param name="report">Guest report.</param>
    /// <param name="events">Guest events.</param>
    /// <param name="cut">Crash position.</param>
    /// <returns>Whether the copies satisfy the durability contract.</returns>
    private static bool JudgeCopies(string report, IReadOnlyList<GuestEvent> events, int cut)
    {
        var fields = Fields(report);
        return fields.GetValueOrDefault("copies") == "ok"
            && Covers(fields.GetValueOrDefault("backups", string.Empty), events, cut, Backup)
            && Covers(fields.GetValueOrDefault("restores", string.Empty), events, cut, Restore);
    }

    /// <summary>Checks that every acknowledged copy of one kind is among the valid copies present.</summary>
    /// <param name="present">Comma-separated valid versions, or "-".</param>
    /// <param name="events">Guest events.</param>
    /// <param name="cut">Crash position.</param>
    /// <param name="prefix">Acknowledgement prefix.</param>
    /// <returns>Whether nothing acknowledged is missing.</returns>
    private static bool Covers(string present, IReadOnlyList<GuestEvent> events, int cut, string prefix)
    {
        var versions = present.Split(',');
        foreach (var item in events)
        {
            if (item.Position <= cut && item.Line.StartsWith(prefix, StringComparison.Ordinal) && Array.IndexOf(versions, item.Line[prefix.Length..]) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks the key obligation at this log position, including the actual final cut.</summary>
    /// <param name="report">Guest report.</param>
    /// <param name="events">Host timeline.</param>
    /// <param name="state">Crash state.</param>
    /// <returns>Whether the profile-specific checks passed.</returns>
    private bool JudgeProfile(string report, IReadOnlyList<GuestEvent> events, CrashState state)
    {
        if (options.Profile.Length == 0)
        {
            return JudgeCopies(report, events, state.Cut);
        }

        if (options.Profile == "paged")
        {
            return true;
        }

        var fields = Fields(report);
        if (fields.GetValueOrDefault("plaintext") != "clear")
        {
            return false;
        }

        if (fields.GetValueOrDefault("open") == "absent")
        {
            return RequiredVersion(events, state.Cut) < 0;
        }

        var phase = Before;
        foreach (var item in events)
        {
            if (item.Position <= state.Cut && item.Line is Rotating or Pending or Rotated)
            {
                phase = item.Line;
            }
        }

        return ValidKey(phase, fields.GetValueOrDefault("key"), fields.GetValueOrDefault("pending"));
    }

    /// <summary>Boots the workload guest on the recording export and cuts its power.</summary>
    /// <param name="port">NBD port.</param>
    /// <param name="log">Request log that also records acknowledgements.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A description of the power cut.</returns>
    /// <exception cref="InvalidDataException">The workload ended before the intended cut.</exception>
    private async Task<string> RecordAsync(int port, WriteLog log, CancellationToken cancellationToken)
    {
        var iso = Path.Combine(options.Work, "run-seed.iso");
        var config = $"MODE=run\nPROFILE={Profile}\nFS={options.FileSystem}\nCOMMITS={options.Commits}\nEVERY={options.Every}\n";
        await GuestSeed.CreateAsync(Path.Combine(options.Work, "run-seed"), iso, options.Guest, config, cancellationToken).ConfigureAwait(false);
        var root = await CreateRootAsync("run-root.qcow2", cancellationToken).ConfigureAwait(false);
        var cutAfter = options.RandomCut ? new SeededSequence(options.Seed).Next(1, options.Commits + 1) : int.MaxValue;
        var acknowledged = 0;
        VirtualMachine? running = null;

        // The cut runs on the receive path, so SIGKILL lands while the guest is still committing.
        void Observe(string line)
        {
            var active = running ?? throw new InvalidOperationException("No recording VM.");
            if (line == Pending || (line.StartsWith(Acknowledgement, StringComparison.Ordinal) && Interlocked.Increment(ref acknowledged) > cutAfter))
            {
                if (options.DuringWrite)
                {
                    log.Record(line, active.PowerCut);
                }
                else
                {
                    log.Record(line);
                    active.PowerCut();
                }

                return;
            }

            log.Record(line);
        }

        await using var ack = new LineChannel(Observe);
        string[] arguments =
        [
            Drive, $"file={root},if=none,id=root,format=qcow2", Device, "virtio-blk-pci,drive=root,bootindex=0", Drive, $"file={iso},media=cdrom,readonly=on",
            Drive, $"file=nbd://127.0.0.1:{port}/live,if=none,id=test,format=raw,cache=none",
            Device, "virtio-blk-pci,drive=test,serial=test",
            Device, "virtio-serial-pci", Chardev, $"socket,id=ack,host=127.0.0.1,port={ack.Port}",
            Device, "virtserialport,chardev=ack,name=ack",
        ];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(WorkloadTimeout);
        using var machine = new VirtualMachine(options.Qemu, arguments, Path.Combine(options.Work, "run-console.log"));
        running = machine;
        await ack.AcceptAsync(timeout.Token).ConfigureAwait(false);
        string? line;
        do
        {
            line = await ack.TryReadAsync(timeout.Token).ConfigureAwait(false);
        }
        while (line is not null && line != CutRecord && !line.StartsWith("FAIL", StringComparison.Ordinal));

        machine.PowerCut();
        ValidateRecording(log, acknowledged, cutAfter, line);
        return $"power cut after {Volatile.Read(ref acknowledged)} acknowledgements (cut point {cutAfter}, last line '{line}')";
    }

    /// <summary>Rejects a recording that missed its requested boundary.</summary>
    /// <param name="log">Recording timeline.</param>
    /// <param name="acknowledged">Commit count.</param>
    /// <param name="cutAfter">Seeded threshold.</param>
    /// <param name="line">Last received line.</param>
    /// <exception cref="InvalidDataException">The intended cut was not observed.</exception>
    private void ValidateRecording(WriteLog log, int acknowledged, int cutAfter, string? line)
    {
        if (acknowledged <= (options.RandomCut ? cutAfter : options.Commits) || (!options.RandomCut && line != CutRecord))
        {
            throw new InvalidDataException($"Incomplete recording after {acknowledged} acknowledgements: {line}");
        }

        if (options.DuringWrite && Count(log.Events, "WRITE-CUT") != 1)
        {
            throw new InvalidDataException("No in-flight write at the cut.");
        }
    }

    /// <summary>Boots the checker guest and checks each crash state through NBD hotplug.</summary>
    /// <param name="nbd">NBD server.</param>
    /// <param name="image">Base disk image.</param>
    /// <param name="size">Disk size.</param>
    /// <param name="log">Recorded requests.</param>
    /// <param name="states">Crash states.</param>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>Verdicts in state order.</returns>
    private async Task<List<StateResult>> CheckAsync(
        NbdServer nbd,
        Microsoft.Win32.SafeHandles.SafeFileHandle image,
        long size,
        WriteLog log,
        IReadOnlyList<CrashState> states,
        CancellationToken cancellationToken)
    {
        var iso = Path.Combine(options.Work, "check-seed.iso");
        await GuestSeed.CreateAsync(Path.Combine(options.Work, "check-seed"), iso, options.Guest, $"MODE=check\nPROFILE={Checker}\n", cancellationToken).ConfigureAwait(false);
        var root = await CreateRootAsync("check-root.qcow2", cancellationToken).ConfigureAwait(false);
        await using var monitor = new LineChannel();
        await using var control = new LineChannel();
        string[] arguments =
        [
            Drive, $"file={root},if=none,id=root,format=qcow2", Device, "virtio-blk-pci,drive=root,bootindex=0", Drive, $"file={iso},media=cdrom,readonly=on",
            Device, "virtio-scsi-pci,id=scsi0", "-qmp", $"tcp:127.0.0.1:{monitor.Port}",
            Device, "virtio-serial-pci",
            Chardev, $"socket,id=ctl,host=127.0.0.1,port={control.Port}", Device, "virtserialport,chardev=ctl,name=ctl",
        ];
        using var machine = new VirtualMachine(options.Qemu, arguments, Path.Combine(options.Work, "check-console.log"));
        using (var boot = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            boot.CancelAfter(BootTimeout);
            await monitor.AcceptAsync(boot.Token).ConfigureAwait(false);
            await control.AcceptAsync(boot.Token).ConfigureAwait(false);
            _guestVersions = await control.ReadAsync(boot.Token).ConfigureAwait(false);
        }

        var qmp = new Qmp(monitor);
        await qmp.StartAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<StateResult>(states.Count);
        var entries = log.Entries;
        var events = log.Events;
        foreach (var state in states)
        {
            var overlay = new BlockOverlay(image, size, log, recording: false);
            for (var index = 0; index < state.Durable; index++)
            {
                overlay.Apply(entries[index]);
            }

            foreach (var index in state.Persisted)
            {
                overlay.Apply(entries[index]);
            }

            nbd.Add(state.Name, overlay);
            var report = await CheckStateAsync(qmp, control, nbd.Port, state.Name, cancellationToken).ConfigureAwait(false);
            nbd.Remove(state.Name);
            var required = RequiredVersion(events, state.Cut);
            results.Add(new(state, required, Judge(report, required) && JudgeProfile(report, events, state), report));
        }

        return results;
    }

    /// <summary>Hotplugs one crash state, asks the guest to check it, and unplugs it.</summary>
    /// <param name="qmp">Monitor.</param>
    /// <param name="control">Guest control channel.</param>
    /// <param name="port">NBD port.</param>
    /// <param name="name">Export and serial name.</param>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>The guest report.</returns>
    private async Task<string> CheckStateAsync(Qmp qmp, LineChannel control, int port, string name, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StateTimeout);
        var node = $"n{name}";
        var device = $"d{name}";
        await qmp.ExecuteAsync(
            $$$"""{"execute":"blockdev-add","arguments":{"driver":"nbd","node-name":"{{{node}}}","server":{"type":"inet","host":"127.0.0.1","port":"{{{port}}}"},"export":"{{{name}}}"}}""",
            timeout.Token).ConfigureAwait(false);
        await qmp.ExecuteAsync(
            $$$"""{"execute":"device_add","arguments":{"driver":"scsi-hd","id":"{{{device}}}","drive":"{{{node}}}","serial":"{{{name}}}","bus":"scsi0.0"}}""",
            timeout.Token).ConfigureAwait(false);
        await control.WriteAsync($"CHECK {name} {options.FileSystem}").ConfigureAwait(false);
        string report;
        do
        {
            report = await control.ReadAsync(timeout.Token).ConfigureAwait(false);
        }
        while (!report.StartsWith($"STATE {name} ", StringComparison.Ordinal));

        await qmp.ExecuteAsync($$$"""{"execute":"device_del","arguments":{"id":"{{{device}}}"}}""", timeout.Token).ConfigureAwait(false);
        await qmp.WaitDeletedAsync(device, timeout.Token).ConfigureAwait(false);
        await qmp.ExecuteAsync($$$"""{"execute":"blockdev-del","arguments":{"node-name":"{{{node}}}"}}""", timeout.Token).ConfigureAwait(false);
        return report;
    }

    /// <summary>Creates a copy-on-write root disk over the read-only base image.</summary>
    /// <param name="name">File name in the work directory.</param>
    /// <param name="cancellationToken">Cancels the tool.</param>
    /// <returns>The overlay path.</returns>
    private async Task<string> CreateRootAsync(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(options.Work, name);
        var tool = Path.Combine(Path.GetDirectoryName(options.Qemu)!, "qemu-img");
        await GuestSeed.RunAsync(tool, ["create", "-q", "-f", "qcow2", "-F", "qcow2", "-b", Path.GetFullPath(options.BaseImage), path], cancellationToken).ConfigureAwait(false);
        return path;
    }

    /// <summary>Writes per-state results and the summary.</summary>
    /// <param name="entries">Recorded requests.</param>
    /// <param name="events">Guest events.</param>
    /// <param name="results">Verdicts.</param>
    /// <param name="cut">Power-cut description.</param>
    /// <param name="failures">NBD protocol failures.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>Completion.</returns>
    private async Task WriteReportAsync(
        IReadOnlyList<LogEntry> entries,
        IReadOnlyList<GuestEvent> events,
        List<StateResult> results,
        string cut,
        string[] failures,
        CancellationToken cancellationToken)
    {
        var table = new StringBuilder("state\twindow\tkind\tdurable\tpersisted\trequired\tverdict\treport\n");
        foreach (var result in results)
        {
            var state = result.State;
            _ = table.Append(
                CultureInfo.InvariantCulture,
                $"{state.Name}\t{state.Window}\t{state.Kind}\t{state.Durable}\t{state.Persisted.Count}\t{result.RequiredVersion}\t{(result.Passed ? "pass" : "FAIL")}\t{result.Report}\n");
        }

        await File.WriteAllTextAsync(Path.Combine(options.Work, "results.tsv"), table.ToString(), cancellationToken).ConfigureAwait(false);
        var failed = results.FindAll(static result => !result.Passed);
        var summary = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"options: {options}\n")
            .Append(CultureInfo.InvariantCulture, $"guest: {_guestVersions}\n")
            .Append(CultureInfo.InvariantCulture, $"{cut}\n")
            .Append(CultureInfo.InvariantCulture, $"requests: {entries.Count} (writes {Count(entries, LogKind.Write)}, flushes {Count(entries, LogKind.Flush)}, ")
            .Append(CultureInfo.InvariantCulture, $"trims {Count(entries, LogKind.Trim)}, fua {Count(entries, null)})\n")
            .Append(CultureInfo.InvariantCulture, $"acknowledgements: {Count(events, Acknowledgement)}, checkpoints: {Count(events, "CKPT ")}, ")
            .Append(CultureInfo.InvariantCulture, $"backups: {Count(events, Backup)}, restores: {Count(events, Restore)}\n")
            .Append(CultureInfo.InvariantCulture, $"crash states: {results.Count}, passed: {results.Count - failed.Count}, failed: {failed.Count}, nbd failures: {failures.Length}\n");
        foreach (var result in failed[..Math.Min(failed.Count, ReportedFailures)])
        {
            _ = summary.Append(CultureInfo.InvariantCulture, $"FAIL {result.State.Name} required={result.RequiredVersion} {result.Report}\n");
        }

        foreach (var failure in failures)
        {
            _ = summary.Append(CultureInfo.InvariantCulture, $"NBD {failure}\n");
        }

        await File.WriteAllTextAsync(Path.Combine(options.Work, "summary.txt"), summary.ToString(), cancellationToken).ConfigureAwait(false);
        await Console.Out.WriteAsync(summary, cancellationToken).ConfigureAwait(false);
    }
}
