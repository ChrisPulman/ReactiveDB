// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Runs malformed inputs with a limit for the time and the allocation of each one.</summary>
/// <param name="maximumBytes">Largest allocation for one input, including short-lived objects.</param>
/// <param name="maximumTime">Longest time for one input. It only has to end, so the limit leaves room for a busy computer.</param>
/// <remarks>Allocations of the whole process are counted, because file readers continue on other threads. Tests that use this run alone.</remarks>
internal sealed class LimitedInputHarness(long maximumBytes, TimeSpan maximumTime)
{
    /// <summary>Longest time for one input of a reader.</summary>
    internal static readonly TimeSpan ReaderTime = TimeSpan.FromSeconds(20);

    /// <summary>Runs every input and describes each failure that the reader does not document.</summary>
    /// <param name="inputs">Finite deterministic inputs.</param>
    /// <param name="decode">Reader under test.</param>
    /// <param name="isDocumented">Whether the reader documents an error.</param>
    /// <param name="token">Corpus timeout.</param>
    /// <returns>Accepted count, rejected count and failures. A reader that does not end stops the corpus.</returns>
    internal async Task<(int Accepted, int Rejected, List<string> Failures)> ClassifyAsync(
        IEnumerable<byte[]> inputs,
        Func<byte[], CancellationToken, Task> decode,
        Func<Exception, bool> isDocumented,
        CancellationToken token)
    {
        var (accepted, rejected, index) = (0, 0, 0);
        var failures = new List<string>();
        foreach (var input in inputs)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            var before = GC.GetTotalAllocatedBytes(true);
            var work = Task.Run(() => decode(input, stop.Token), CancellationToken.None);
            var ended = await Task.WhenAny(work, Task.Delay(maximumTime, token)) == work;
            var error = ended ? await FailureAsync(work) : null;
            var bytes = GC.GetTotalAllocatedBytes(true) - before;
            await stop.CancelAsync();
            token.ThrowIfCancellationRequested();
            if (!ended)
            {
                failures.Add(Describe(index, "did not end", input));
                break;
            }

            if (bytes > maximumBytes)
            {
                failures.Add(Describe(index, string.Create(CultureInfo.InvariantCulture, $"allocated {bytes} bytes"), input));
            }

            if (error is not null && !isDocumented(error))
            {
                failures.Add(Describe(index, $"{error.GetType().FullName}: {error.Message}", input));
            }

            accepted += error is null ? 1 : 0;
            rejected += error is null ? 0 : 1;
            index++;
        }

        return (accepted, rejected, failures);
    }

    /// <summary>Describes a failure so that it can be repeated.</summary>
    /// <param name="index">Number of the input.</param>
    /// <param name="problem">What happened.</param>
    /// <param name="input">Input.</param>
    /// <returns>Description with the whole input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Describe(int index, string problem, byte[] input) =>
        string.Create(CultureInfo.InvariantCulture, $"case {index} {problem} [{Convert.ToHexString(input)}]");

    /// <summary>Gets the error of ended work.</summary>
    /// <param name="work">Ended work.</param>
    /// <returns>Error or null.</returns>
    private static async Task<Exception?> FailureAsync(Task work)
    {
        await work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return work.Exception?.InnerException;
    }
}
