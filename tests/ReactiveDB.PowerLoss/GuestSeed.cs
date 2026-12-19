// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.PowerLoss;

/// <summary>Creates NoCloud seed media and host disk images with stock tools.</summary>
internal static class GuestSeed
{
    /// <summary>Cloud-init user data that mounts the seed and starts the guest agent as root.</summary>
    private const string UserData = """
        #cloud-config
        runcmd:
          - [sh, -c, "mkdir -p /run/r07-seed && mount -o ro /dev/sr0 /run/r07-seed && bash /run/r07-seed/guest.sh > /dev/ttyS0 2>&1"]

        """;

    /// <summary>Writes a seed ISO.</summary>
    /// <param name="directory">Scratch directory for the ISO contents.</param>
    /// <param name="iso">Output ISO path.</param>
    /// <param name="guest">Native AOT guest workload.</param>
    /// <param name="config">Shell assignments read by the guest agent.</param>
    /// <param name="cancellationToken">Cancels the tool.</param>
    /// <returns>Completion.</returns>
    internal static async Task CreateAsync(string directory, string iso, string guest, string config, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "user-data"), UserData, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(directory, "meta-data"), $"instance-id: r07-{Guid.NewGuid():N}\nlocal-hostname: r07\n", cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(directory, "config"), config, cancellationToken).ConfigureAwait(false);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "guest.sh"), Path.Combine(directory, "guest.sh"), overwrite: true);
        File.Copy(guest, Path.Combine(directory, "guest"), overwrite: true);
        await RunAsync("genisoimage", ["-quiet", "-output", iso, "-volid", "cidata", "-joliet", "-rock", directory], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a freshly formatted raw disk image.</summary>
    /// <param name="path">Image path.</param>
    /// <param name="fileSystem">ext4 or xfs.</param>
    /// <param name="size">Image size in bytes.</param>
    /// <param name="cancellationToken">Cancels the tool.</param>
    /// <returns>Completion.</returns>
    internal static async Task FormatAsync(string path, string fileSystem, long size, CancellationToken cancellationToken)
    {
        await using (var image = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            image.SetLength(size);
        }

        string[] arguments = fileSystem == "xfs"
            ? ["-q", "-f", path]
            : ["-q", "-F", "-E", "lazy_itable_init=0,lazy_journal_init=0", path];
        await RunAsync($"mkfs.{fileSystem}", arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a tool and requires success.</summary>
    /// <param name="tool">Executable.</param>
    /// <param name="arguments">Arguments.</param>
    /// <param name="cancellationToken">Cancels the tool.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The tool failed.</exception>
    internal static async Task RunAsync(string tool, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(tool) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {tool}.");
#if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync(cancellationToken).ConfigureAwait(false);
        var failed = status.ExitCode != 0 || status.Signal is not null;
#else
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var failed = process.ExitCode != 0;
#endif
        if (failed)
        {
            throw new InvalidOperationException($"{tool} failed.");
        }
    }
}
