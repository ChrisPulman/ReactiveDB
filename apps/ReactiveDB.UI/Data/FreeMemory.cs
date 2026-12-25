// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Data;

/// <summary>Measures the memory that other programs have left.</summary>
internal static class FreeMemory
{
    /// <summary>File in which Linux describes its memory.</summary>
    private const string LinuxFile = "/proc/meminfo";

    /// <summary>Line with the memory that programs can use without swapping.</summary>
    private const string LinuxLine = "MemAvailable:";

    /// <summary>Unit after the number in that line.</summary>
    private const string LinuxUnit = "kB";

    /// <summary>Bytes in that unit.</summary>
    private const long LinuxUnitBytes = 1024;

    /// <summary>Length of the description that Windows returns, in values of 8 bytes.</summary>
    private const int WindowsLength = 8;

    /// <summary>Position of the free memory in that description.</summary>
    private const int WindowsPosition = 2;

    /// <summary>Measures the memory that this program can still use.</summary>
    /// <returns>Bytes, or zero when it is unknown.</returns>
    internal static long Measure()
    {
        // The runtime knows nothing before its first collection, which is when most databases are opened.
        var memory = GC.GetGCMemoryInfo();
        return Combine(Ask(), memory.TotalAvailableMemoryBytes, memory.MemoryLoadBytes, Environment.WorkingSet);
    }

    /// <summary>Combines what the system and the runtime know.</summary>
    /// <param name="free">Free memory of the computer, or zero when the system did not tell it.</param>
    /// <param name="limit">Memory of the computer or limit of this program, or zero when the runtime did not measure it yet.</param>
    /// <param name="used">Memory that all programs used at the latest collection.</param>
    /// <param name="own">Memory that this program uses.</param>
    /// <returns>Bytes, or zero when it is unknown.</returns>
    internal static long Combine(long free, long limit, long used, long own)
    {
        if (limit == 0)
        {
            return free;
        }

        return free == 0 ? Math.Max(1, limit - Math.Max(used, own)) : Math.Min(free, Math.Max(1, limit - own));
    }

    /// <summary>Asks the operating system for its free memory.</summary>
    /// <returns>Bytes, or zero when it is unknown.</returns>
    private static long Ask()
    {
        if (OperatingSystem.IsWindows())
        {
            Span<ulong> status = stackalloc ulong[WindowsLength];
            status[0] = WindowsLength * sizeof(ulong);
            return NativeMethods.ReadMemory(status) ? (long)status[WindowsPosition] : 0;
        }

        return OperatingSystem.IsLinux() ? AskLinux() : 0;
    }

    /// <summary>Reads the free memory of Linux.</summary>
    /// <returns>Bytes, or zero when it is unknown.</returns>
    private static long AskLinux()
    {
        try
        {
            foreach (var line in File.ReadLines(LinuxFile))
            {
                if (!line.StartsWith(LinuxLine, StringComparison.Ordinal))
                {
                    continue;
                }

                var number = line.AsSpan(LinuxLine.Length).Trim().TrimEnd(LinuxUnit);
                return long.TryParse(number, NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var size) ? size * LinuxUnitBytes : 0;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A protected system hides the file. The runtime then tells what it knows.
        }

        return 0;
    }
}
