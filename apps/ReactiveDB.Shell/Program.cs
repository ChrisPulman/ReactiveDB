// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.Shell;

/// <summary>Native AOT executable entry point.</summary>
public static class Program
{
    /// <summary>Runs the batch shell with process streams and interrupt cancellation.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Process exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        using var cancellation = new ShellInterrupt(!Console.IsInputRedirected);
        using var registration = PosixSignalRegistration.Create(PosixSignal.SIGINT, Interrupt(cancellation));
        return await ShellApplication.RunAsync(args, Console.In, Console.Out, Console.Error, cancellation, cancellation.Token).ConfigureAwait(false);
    }

    /// <summary>Translates the interrupt into cooperative cancellation so disposal can finish.</summary>
    /// <param name="cancellation">Source owned by this invocation.</param>
    /// <returns>Signal callback.</returns>
    internal static Action<PosixSignalContext> Interrupt(ShellInterrupt cancellation) => signal =>
    {
        signal.Cancel = true;
        cancellation.Cancel();
    };
}
