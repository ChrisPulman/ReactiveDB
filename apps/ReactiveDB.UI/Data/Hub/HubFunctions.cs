// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>
/// Table functions through which the engine reads rows of other sources. Their columns have fixed types, so that one engine can read any table:
/// a query names the read that it needs by a number, and the columns that it uses take the next free position of their type.
/// </summary>
internal static class HubFunctions
{
    /// <summary>Number of different types.</summary>
    internal const int Slots = 5;

    /// <summary>Name of the extension that holds the functions.</summary>
    internal const string ExtensionName = "sources";

    /// <summary>Rows of the first batch, which is small so that a preview starts at once and reads little.</summary>
    private const int FirstBatch = 64;

    /// <summary>Growth of the batches.</summary>
    private const int Growth = 2;

    /// <summary>Numbers of columns of each type. A query uses the smallest function that is large enough.</summary>
    private static readonly int[] Widths = [4, 16, 64, 256, 1024];

    /// <summary>First letters of the columns by type.</summary>
    private static readonly string[] Prefixes = ["i", "f", "m", "b", "s"];

    /// <summary>.NET types of the columns by type.</summary>
    private static readonly Type[] Types = [typeof(long), typeof(double), typeof(decimal), typeof(bool), typeof(string)];

    /// <summary>Creates the functions.</summary>
    /// <param name="find">Finds a read by its number.</param>
    /// <returns>The extension of an engine.</returns>
    internal static ApplicationTableExtension Create(Func<long, HubScan> find)
    {
        var functions = new ApplicationTableFunction[Widths.Length];
        for (var index = 0; index < functions.Length; index++)
        {
            var width = Widths[index];
            var columns = new List<ApplicationTableColumn>(width * Slots);
            for (var slot = 0; slot < Slots; slot++)
            {
                for (var position = 0; position < width; position++)
                {
                    columns.Add(new(Column((HubSlot)slot, position), Types[slot]));
                }
            }

            functions[index] = new(Name(width), [typeof(long)], columns, (scan, token) => ReadAsync(find((long)scan.Arguments[0]!), token)) { EnablePushdown = false };
        }

        return new(ExtensionName, "1.0.0", functions);
    }

    /// <summary>Selects the smallest function for a number of columns.</summary>
    /// <param name="columns">Largest number of columns of one type.</param>
    /// <returns>Number of columns of each type.</returns>
    /// <exception cref="NotSupportedException">The table is too wide.</exception>
    internal static int WidthFor(int columns)
    {
        foreach (var width in Widths)
        {
            if (columns <= width)
            {
                return width;
            }
        }

        throw new NotSupportedException($"A query can read at most {Widths[^1]:N0} columns of one type from a combined table. Name the columns that you need instead of using *.");
    }

    /// <summary>Names a column of the functions.</summary>
    /// <param name="slot">Type.</param>
    /// <param name="position">Position among the columns of that type.</param>
    /// <returns>Column name.</returns>
    internal static string Column(HubSlot slot, int position) => Prefixes[(int)slot] + position.ToString(CultureInfo.InvariantCulture);

    /// <summary>Writes the call that starts a read.</summary>
    /// <param name="width">Number of columns of each type.</param>
    /// <param name="id">Number of the read.</param>
    /// <returns>SQL.</returns>
    internal static string Call(int width, long id) => $"{Name(width)}({id.ToString(CultureInfo.InvariantCulture)})";

    /// <summary>Names a function.</summary>
    /// <param name="width">Number of columns of each type.</param>
    /// <returns>Function name.</returns>
    private static string Name(int width) => $"app_{width.ToString(CultureInfo.InvariantCulture)}";

#if NET11_0_OR_GREATER
    /// <summary>Creates an empty batch.</summary>
    /// <param name="size">Rows that it receives.</param>
    /// <returns>The batch.</returns>
    private static List<object?[]> CreateBatch(int size) => [with(size)];
#else
    /// <summary>Creates an empty batch.</summary>
    /// <param name="size">Rows that it receives.</param>
    /// <returns>The batch.</returns>
    private static List<object?[]> CreateBatch(int size) => new(size);
#endif

    /// <summary>Reads the rows from their source in batches.</summary>
    /// <param name="scan">What to read.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Rows in batches.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(HubScan scan, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = scan.Table.Source.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        var size = FirstBatch;
        var batch = CreateBatch(size);
        await foreach (var result in channel.ExecuteAsync(scan.Table.Source.Dialect.Select(scan.Query), ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            await foreach (var row in (result.Rows?.Rows ?? AsyncEnumerable.Empty<object?[]>()).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                batch.Add(scan.Convert(row));
                if (batch.Count < size)
                {
                    continue;
                }

                scan.Add(batch.Count);
                yield return batch;
                size = Math.Min(size * Growth, ApplicationTableFunction.MaximumBatchSize);
                batch = CreateBatch(size);
            }
        }

        scan.Add(batch.Count);
        yield return batch;
    }
}
