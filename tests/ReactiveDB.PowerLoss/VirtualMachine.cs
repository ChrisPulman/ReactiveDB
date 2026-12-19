// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

namespace ReactiveDB.PowerLoss;

/// <summary>A disposable QEMU/KVM virtual machine whose power can be cut with SIGKILL.</summary>
internal sealed class VirtualMachine : IDisposable
{
    /// <summary>Guest memory in MiB.</summary>
    private const int MemoryMiB = 1024;

    /// <summary>Running QEMU process.</summary>
    private readonly Process _process;

    /// <summary>Initializes a new instance of the <see cref="VirtualMachine"/> class and starts QEMU.</summary>
    /// <param name="qemu">QEMU system emulator path.</param>
    /// <param name="arguments">Machine-specific arguments.</param>
    /// <param name="console">Serial console log path.</param>
    /// <exception cref="InvalidOperationException">QEMU could not be started.</exception>
    internal VirtualMachine(string qemu, IEnumerable<string> arguments, string console)
    {
        var start = new ProcessStartInfo(qemu) { RedirectStandardInput = true, UseShellExecute = false };
        string[] common =
        [
            "-machine", "q35,accel=kvm", "-cpu", "host", "-smp", "2", "-m", MemoryMiB.ToString(CultureInfo.InvariantCulture),
            "-display", "none", "-monitor", "none", "-nic", "none", "-serial", $"file:{console}", "-no-reboot",
        ];
        foreach (var argument in common)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        _process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {qemu}.");
    }

    /// <summary>Gets a value indicating whether QEMU has exited.</summary>
    internal bool HasExited => _process.HasExited;

    /// <inheritdoc/>
    public void Dispose()
    {
        PowerCut();
        _process.Dispose();
    }

    /// <summary>Cuts power immediately: SIGKILL gives QEMU no chance to flush anything.</summary>
    internal void PowerCut()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
        }

        _process.WaitForExit();
    }
}
