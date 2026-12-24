// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams retained Delta Lake JSON log versions without opening data files.</summary>
public static class DeltaLakeHistory
{
    /// <summary>Default byte budget for a single action.</summary>
    private const int LineBudget = 16 * 1024 * 1024;

    /// <summary>Gets the maximum physical line size in bytes when no limit is supplied.</summary>
    public static int DefaultMaximumLineBytes => LineBudget;

    /// <summary>Reads commit summaries over an inclusive, ascending range.</summary>
    /// <param name="firstVersion">First retained version to open.</param>
    /// <param name="lastVersion">Last version to open.</param>
    /// <param name="resolver">Opens a relative JSON log path. The reader disposes each stream.</param>
    /// <param name="cancellationToken">Cancels resolution and enumeration.</param>
    /// <returns>A lazy stream of commit summaries with detached JSON payloads.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range or line limit is invalid.</exception>
    /// <exception cref="ArgumentNullException">The resolver is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<DeltaLakeCommit> ReadAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken) =>
        ReadAsync(firstVersion, lastVersion, resolver, DefaultMaximumLineBytes, cancellationToken);

    /// <summary>Reads commit summaries over an inclusive, ascending range.</summary>
    /// <param name="firstVersion">First retained version to open.</param>
    /// <param name="lastVersion">Last version to open.</param>
    /// <param name="resolver">Opens a relative JSON log path. The reader disposes each stream.</param>
    /// <param name="maximumLineBytes">Positive byte limit per line excluding LF, including any CR and BOM.</param>
    /// <param name="cancellationToken">Cancels resolution and enumeration.</param>
    /// <returns>A lazy stream of commit summaries with detached JSON payloads.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range or line limit is invalid.</exception>
    /// <exception cref="ArgumentNullException">The resolver is null.</exception>
    public static IAsyncEnumerable<DeltaLakeCommit> ReadAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        int maximumLineBytes,
        CancellationToken cancellationToken)
    {
        Validate(firstVersion, lastVersion, resolver, maximumLineBytes);
        return ReadCoreAsync(firstVersion, lastVersion, resolver, maximumLineBytes, cancellationToken);
    }

    /// <summary>Reads raw actions in file order over an inclusive, ascending range.</summary>
    /// <param name="firstVersion">First retained version to open.</param>
    /// <param name="lastVersion">Last version to open.</param>
    /// <param name="resolver">Opens a relative JSON log path. The reader disposes each stream.</param>
    /// <param name="cancellationToken">Cancels resolution and enumeration.</param>
    /// <returns>A lazy stream of raw actions in file order with detached JSON payloads.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range or line limit is invalid.</exception>
    /// <exception cref="ArgumentNullException">The resolver is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<DeltaLakeAction> ReadActionsAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken) =>
        ReadActionsAsync(firstVersion, lastVersion, resolver, DefaultMaximumLineBytes, cancellationToken);

    /// <summary>Reads raw actions in file order over an inclusive, ascending range.</summary>
    /// <param name="firstVersion">First retained version to open.</param>
    /// <param name="lastVersion">Last version to open.</param>
    /// <param name="resolver">Opens a relative JSON log path. The reader disposes each stream.</param>
    /// <param name="maximumLineBytes">Positive byte limit per line excluding LF, including any CR and BOM.</param>
    /// <param name="cancellationToken">Cancels resolution and enumeration.</param>
    /// <returns>A lazy stream of raw actions in file order with detached JSON payloads.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range or line limit is invalid.</exception>
    /// <exception cref="ArgumentNullException">The resolver is null.</exception>
    public static IAsyncEnumerable<DeltaLakeAction> ReadActionsAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        int maximumLineBytes,
        CancellationToken cancellationToken)
    {
        Validate(firstVersion, lastVersion, resolver, maximumLineBytes);
        return ReadActionsCoreAsync(firstVersion, lastVersion, resolver, maximumLineBytes, cancellationToken);
    }

    /// <summary>Checks arguments before returning the lazy stream.</summary>
    /// <param name="firstVersion">First version.</param>
    /// <param name="lastVersion">Last version.</param>
    /// <param name="resolver">Stream factory.</param>
    /// <param name="maximumLineBytes">Line limit.</param>
    private static void Validate(long firstVersion, long lastVersion, Func<string, CancellationToken, ValueTask<Stream>> resolver, int maximumLineBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstVersion);
        ArgumentOutOfRangeException.ThrowIfLessThan(lastVersion, firstVersion);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLineBytes);
    }

    /// <summary>Opens one version using the invariant transaction log naming convention.</summary>
    /// <param name="version">Commit version.</param>
    /// <param name="resolver">Stream factory.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>An owned stream.</returns>
    /// <exception cref="InvalidDataException">The resolver returned no stream.</exception>
    private static async ValueTask<Stream> OpenAsync(long version, Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var path = string.Create(CultureInfo.InvariantCulture, $"_delta_log/{version:D20}.json");
        return await resolver(path, token).ConfigureAwait(false) ?? throw new InvalidDataException("Delta log resolver returned no stream.");
    }

    /// <summary>Enumerates commits without reading ahead to another version.</summary>
    /// <param name="firstVersion">First version.</param>
    /// <param name="lastVersion">Last version.</param>
    /// <param name="resolver">Stream factory.</param>
    /// <param name="maximumLineBytes">Physical line limit.</param>
    /// <param name="cancellationToken">Combined cancellation signal.</param>
    /// <returns>Ordered summaries.</returns>
    private static async IAsyncEnumerable<DeltaLakeCommit> ReadCoreAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        int maximumLineBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var version = firstVersion;; version++)
        {
            var entry = new DeltaHistoryEntry(version);
            await using (var stream = await OpenAsync(version, resolver, cancellationToken).ConfigureAwait(false))
            {
                await foreach (var line in DeltaHistoryLines.ReadAsync(stream, maximumLineBytes, cancellationToken).ConfigureAwait(false))
                {
                    _ = entry.Append(line, false);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            yield return entry.Finish();
            if (version == lastVersion)
            {
                yield break;
            }
        }
    }

    /// <summary>Enumerates actions without reading ahead to another version.</summary>
    /// <param name="firstVersion">First version.</param>
    /// <param name="lastVersion">Last version.</param>
    /// <param name="resolver">Stream factory.</param>
    /// <param name="maximumLineBytes">Physical line limit.</param>
    /// <param name="cancellationToken">Combined cancellation signal.</param>
    /// <returns>Ordered actions.</returns>
    private static async IAsyncEnumerable<DeltaLakeAction> ReadActionsCoreAsync(
        long firstVersion,
        long lastVersion,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        int maximumLineBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var version = firstVersion;; version++)
        {
            var entry = new DeltaHistoryEntry(version);
            await using (var stream = await OpenAsync(version, resolver, cancellationToken).ConfigureAwait(false))
            {
                await foreach (var line in DeltaHistoryLines.ReadAsync(stream, maximumLineBytes, cancellationToken).ConfigureAwait(false))
                {
                    yield return entry.Append(line, true)!;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            entry.ValidateNotEmpty();
            if (version == lastVersion)
            {
                yield break;
            }
        }
    }
}
