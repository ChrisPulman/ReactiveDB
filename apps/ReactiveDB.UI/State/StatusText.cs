// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Writes counts, durations and sizes the same way everywhere.</summary>
internal static class StatusText
{
    /// <summary>Factor between size units.</summary>
    private const double Kibibyte = 1024;

    /// <summary>Size units.</summary>
    private static readonly string[] Units = ["bytes", "KiB", "MiB", "GiB", "TiB"];

    /// <summary>Counts rows.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>Text such as <c>1 row</c> or <c>2,000 rows</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Rows(long count) => Count(count, "row");

    /// <summary>Describes finished work.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="elapsed">Duration.</param>
    /// <returns>Text such as <c>1 row in 41 ms</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Rows(long rows, TimeSpan elapsed) => $"{Rows(rows)} in {Duration(elapsed)}";

    /// <summary>Counts things whose plural is regular, also after a consonant and y.</summary>
    /// <param name="count">Number of things.</param>
    /// <param name="thing">Name of one thing.</param>
    /// <returns>Text with the matching singular or plural.</returns>
    internal static string Count(long count, string thing) => (count, thing) switch
    {
        (1, _) => $"1 {thing}",
        (_, [.., not ('a' or 'e' or 'o' or 'u'), 'y']) => $"{count:N0} {thing[..^1]}ies",
        _ => $"{count:N0} {thing}s",
    };

    /// <summary>Formats a duration without distracting precision.</summary>
    /// <param name="elapsed">Duration.</param>
    /// <returns>Milliseconds, seconds, minutes or hours.</returns>
    internal static string Duration(TimeSpan elapsed) => elapsed switch
    {
        { TotalSeconds: < 1 } => $"{(int)elapsed.TotalMilliseconds} ms",
        { TotalMinutes: < 1 } => $"{elapsed.TotalSeconds:N1} s",
        { TotalHours: < 1 } => $"{elapsed.Minutes} min {elapsed.Seconds} s",
        _ => $"{(int)elapsed.TotalHours:N0} h {elapsed.Minutes} min",
    };

    /// <summary>Formats a size.</summary>
    /// <param name="bytes">Number of bytes.</param>
    /// <returns>Text with the unit that keeps the number short.</returns>
    internal static string Size(long bytes)
    {
        var value = (double)bytes;
        var unit = 0;
        while (Math.Abs(value) >= Kibibyte && unit < Units.Length - 1)
        {
            value /= Kibibyte;
            unit++;
        }

        return unit == 0 ? Count(bytes, "byte") : $"{value:0.#} {Units[unit]}";
    }

    /// <summary>Describes where rows are kept.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="memory">Bytes in memory.</param>
    /// <param name="disk">Bytes in temporary files.</param>
    /// <returns>Text such as <c>1,000,000 rows, 16 MiB in memory, 7.3 MiB on disk</c>.</returns>
    internal static string Storage(long rows, long memory, long disk) =>
        $"{Rows(rows)}, {Size(memory)} in memory{(disk == 0 ? string.Empty : $", {Size(disk)} on disk")}";
}
