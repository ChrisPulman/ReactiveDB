// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Infers CSV column types without retaining sampled rows.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Infers declarations from accepted records at the current parser position.</summary>
    /// <param name="cursor">Parser positioned on the first record after skipped rows.</param>
    /// <param name="first">Current record, used as data when there is no header.</param>
    /// <param name="width">Expected field count.</param>
    /// <param name="options">CSV sampling and width policies.</param>
    /// <param name="prefix">Optional bounded prefix retained for replay.</param>
    /// <param name="token">Inference cancellation.</param>
    /// <returns>Inferred SQL declarations.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="FormatException">A record violates the configured width policy.</exception>
    private static async ValueTask<string?[]> InferStreamAsync(
        IAsyncEnumerator<string?[]> cursor,
        string?[] first,
        int width,
        SqlFileOptions options,
        List<string?[]>? prefix,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var types = new string?[width];
        var wide = new bool[width];
        var accepted = 0L;
        if (!options.Header)
        {
            accepted += Observe(first, width, options, types, wide);
        }

        while (options.SampleSize < 0 || accepted < options.SampleSize)
        {
            token.ThrowIfCancellationRequested();
            if (!await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                break;
            }

            token.ThrowIfCancellationRequested();
            prefix?.Add(cursor.Current);
            accepted += Observe(cursor.Current, width, options, types, wide);
        }

        for (var index = 0; index < width; index++)
        {
            types[index] ??= Varchar;
        }

        return types;
    }

    /// <summary>Normalizes and adds one accepted row to per-column inference state.</summary>
    /// <param name="source">Unnormalized record.</param>
    /// <param name="width">Expected field count.</param>
    /// <param name="options">CSV width and inference policies.</param>
    /// <param name="types">Accumulated column types.</param>
    /// <param name="wide">Columns containing integers unsafe to represent as doubles.</param>
    /// <returns>One for an accepted row, or zero when skipped.</returns>
    private static int Observe(string?[] source, int width, SqlFileOptions options, string?[] types, bool[] wide)
    {
        var row = Normalize(source, width, options);
        if (row is null)
        {
            return 0;
        }

        for (var index = 0; index < width; index++)
        {
            if (row[index] is not { } text)
            {
                continue;
            }

            var type = Merge(types[index], Kind(text, ref wide[index]));
            types[index] = type == Double && wide[index] ? Varchar : type;
        }

        return 1;
    }
}
