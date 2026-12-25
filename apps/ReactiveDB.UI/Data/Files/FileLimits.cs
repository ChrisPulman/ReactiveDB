// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Limits that stop a small file from filling the memory or the disk. They only apply until the user allows a file to exceed them.</summary>
internal static class FileLimits
{
    /// <summary>Decoded data that every file may hold.</summary>
    private const long SmallestDecoded = 4L * 1024 * 1024 * 1024;

    /// <summary>Largest usual ratio between decoded data and the size of a file.</summary>
    private const long LargestRatio = 200;

    /// <summary>Values that every file may hold.</summary>
    private const long SmallestValues = 1_000_000_000;

    /// <summary>Largest usual number of values for each byte of a file. Repeated values take almost no space.</summary>
    private const long ValuesPerByte = 1000;

    /// <summary>Limits of single files that replace the usual ones, by full path.</summary>
    private static readonly ConcurrentDictionary<string, long> Changed = new(StringComparer.Ordinal);

    /// <summary>Gets a signal raised on a worker thread when a file exceeds its limits.</summary>
    internal static Signal<FileLimitException> Exceeded { get; } = new();

    /// <summary>Lets a file exceed the limits until the application closes.</summary>
    /// <param name="path">Full path.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Allow(string path) => Set(path, long.MaxValue);

    /// <summary>Changes the amount of data that a file may hold.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="bytes">Bytes after the compression is removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Set(string path, long bytes) => Changed[path] = bytes;

    /// <summary>Reports whether the user allowed a file to exceed the limits.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Whether no limit applies.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAllowed(string path) => Changed.TryGetValue(path, out var bytes) && bytes == long.MaxValue;

    /// <summary>Gets the amount of data that a file may hold after its compression is removed.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Bytes.</returns>
    internal static long DecodedBytes(string path) =>
        Changed.TryGetValue(path, out var bytes) ? bytes : Math.Max(SmallestDecoded, SaturatedProduct(new FileInfo(path).Length, LargestRatio));

    /// <summary>Gets the limits of a Parquet file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The limits.</returns>
    internal static ParquetReadLimits Parquet(string path)
    {
        var values = Values(path);
        return new(long.MaxValue, values, values, DecodedBytes(path));
    }

    /// <summary>Gets the limits of an Arrow file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The limits.</returns>
    internal static ArrowReadLimits Arrow(string path)
    {
        var values = Values(path);
        return new(long.MaxValue, values, values);
    }

    /// <summary>Reads rows and explains the error of a reader that reached its limits.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="rows">Rows of one file.</param>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The same rows.</returns>
    /// <exception cref="FileLimitException">The file holds more than its limits allow.</exception>
    internal static async IAsyncEnumerable<T> GuardAsync<T>(IAsyncEnumerable<T> rows, string path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var enumerator = rows.GetAsyncEnumerator(cancellationToken);
        while (await MoveAsync(enumerator, path).ConfigureAwait(false))
        {
            yield return enumerator.Current;
        }
    }

    /// <summary>Reads the next row and explains the error of a reader that reached its limits.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="rows">Rows of one file.</param>
    /// <param name="path">Full path.</param>
    /// <returns>Whether a row was read.</returns>
    /// <exception cref="FileLimitException">The file holds more than its limits allow.</exception>
    internal static async ValueTask<bool> MoveAsync<T>(IAsyncEnumerator<T> rows, string path)
    {
        try
        {
            return await rows.MoveNextAsync().ConfigureAwait(false);
        }
        catch (InvalidDataException error) when (IsLimit(error) && !IsAllowed(path))
        {
            throw Exceed(path, error);
        }
    }

    /// <summary>Announces that a file exceeds its limits.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="error">Error of the reader, or null.</param>
    /// <returns>The error to throw.</returns>
    internal static FileLimitException Exceed(string path, Exception? error)
    {
        var size = StatusText.Size(new FileInfo(path).Length);
        var limit = StatusText.Size(DecodedBytes(path));
        var text = $"{Path.GetFileName(path)} has {size} but holds more than {limit}, or an unusual number of values. Damaged and hostile files do that to fill the memory.";
        var explained = error is null ? new FileLimitException(text) { FilePath = path } : new(text, error) { FilePath = path };
        Exceeded.OnNext(explained);
        return explained;
    }

    /// <summary>Recognizes the errors of the readers.</summary>
    /// <param name="error">Reported error.</param>
    /// <returns>Whether a limit was reached.</returns>
    private static bool IsLimit(InvalidDataException error) =>
        error.Message.EndsWith("limit.", StringComparison.Ordinal) || error.Message.EndsWith("ceiling.", StringComparison.Ordinal);

    /// <summary>Gets the number of values that a file may hold.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The number.</returns>
    private static long Values(string path) => IsAllowed(path) ? long.MaxValue : Math.Max(SmallestValues, SaturatedProduct(new FileInfo(path).Length, ValuesPerByte));

    /// <summary>Multiplies without an overflow.</summary>
    /// <param name="value">Size.</param>
    /// <param name="factor">Factor.</param>
    /// <returns>The product, or the largest number.</returns>
    private static long SaturatedProduct(long value, long factor) => value > long.MaxValue / factor ? long.MaxValue : value * factor;
}
