// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>The running processes, recent paths and live Explorer rows observed after a shell open.</summary>
/// <param name="Processes">ReactiveDB process IDs.</param>
/// <param name="Window">The numeric identity of the original window.</param>
/// <param name="Paths">The saved recent paths.</param>
/// <param name="Sources">The accessible names of top-level source rows.</param>
internal sealed record UiShellOpenEvidence(int[] Processes, long Window, string[] Paths, string[] Sources)
{
    /// <summary>Checks that the original process and window show exactly one live row per exact saved path.</summary>
    /// <param name="process">The process started by the first shell open.</param>
    /// <param name="window">The window already observed, or zero for the first open.</param>
    /// <param name="expected">The expected full paths.</param>
    /// <returns>Whether the shell opens have reached the expected state.</returns>
    internal bool Matches(int process, long window, string[] expected) =>
        Processes is [var only] && only == process && Window != 0 && (window == 0 || Window == window)
        && Paths.Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal)
        && Sources.Length == expected.Length
        && Array.TrueForAll(expected, path =>
            Array.FindAll(Sources, row => row.StartsWith($"{Path.GetFileName(path)}, data source, ", StringComparison.Ordinal)).Length == 1);
}
