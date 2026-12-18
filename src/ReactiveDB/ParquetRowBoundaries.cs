// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Indexes logical rows in complete nested leaf level streams.</summary>
internal static class ParquetRowBoundaries
{
    /// <summary>Validates nested levels and returns row starts followed by the entry count.</summary>
    /// <param name="repetition">Complete repetition stream across pages.</param>
    /// <param name="definition">Matching definition stream, including absent markers.</param>
    /// <param name="repeatedAncestorDefinitionLevels">Increasing definition thresholds for repeated ancestors.</param>
    /// <param name="maxDefinitionLevel">Maximum schema definition level.</param>
    /// <param name="rowCount">Declared logical row count.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Row starts and a terminal sentinel.</returns>
    /// <exception cref="FormatException">Invalid lengths or row count.</exception>
    internal static int[] Create(uint[] repetition, uint[] definition, IReadOnlyList<int> repeatedAncestorDefinitionLevels, int maxDefinitionLevel, int rowCount, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repetition);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(repeatedAncestorDefinitionLevels);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDefinitionLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        cancellationToken.ThrowIfCancellationRequested();
        if (repetition.Length != definition.Length || rowCount > repetition.Length)
        {
            throw new FormatException("Level lengths or declared row count are invalid.");
        }

        ValidateThresholds(repeatedAncestorDefinitionLevels, maxDefinitionLevel, cancellationToken);
        ValidateStream(repetition, definition, repeatedAncestorDefinitionLevels, maxDefinitionLevel, rowCount, cancellationToken);

        var starts = new int[checked(rowCount + 1)];
        var row = 0;
        for (var entry = 0; entry < repetition.Length; entry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (repetition[entry] != 0)
            {
                continue;
            }

            starts[row] = entry;
            row++;
        }

        starts[row] = repetition.Length;
        return starts;
    }

    /// <summary>Validates schema thresholds.</summary>
    /// <param name="repeatedAncestorDefinitionLevels">Ancestor thresholds.</param>
    /// <param name="maxDefinitionLevel">Schema maximum.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <exception cref="ArgumentException">Invalid thresholds.</exception>
    private static void ValidateThresholds(IReadOnlyList<int> repeatedAncestorDefinitionLevels, int maxDefinitionLevel, CancellationToken cancellationToken)
    {
        var previousThreshold = 0;
        foreach (var threshold in repeatedAncestorDefinitionLevels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (threshold <= previousThreshold || threshold > maxDefinitionLevel)
            {
                throw new ArgumentException("Repeated definition thresholds must increase within the schema range.", nameof(repeatedAncestorDefinitionLevels));
            }

            previousThreshold = threshold;
        }
    }

    /// <summary>Validates stream transitions and declared rows.</summary>
    /// <param name="repetition">Repetition levels.</param>
    /// <param name="definition">Definition levels.</param>
    /// <param name="repeatedAncestorDefinitionLevels">Ancestor thresholds.</param>
    /// <param name="maxDefinitionLevel">Schema maximum.</param>
    /// <param name="rowCount">Declared rows.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <exception cref="FormatException">Malformed stream.</exception>
    private static void ValidateStream(
        uint[] repetition,
        uint[] definition,
        IReadOnlyList<int> repeatedAncestorDefinitionLevels,
        int maxDefinitionLevel,
        int rowCount,
        CancellationToken cancellationToken)
    {
        var rows = 0;
        for (var entry = 0; entry < repetition.Length; entry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var level = repetition[entry];
            if (level > repeatedAncestorDefinitionLevels.Count || definition[entry] > maxDefinitionLevel)
            {
                throw new FormatException("Level exceeds the schema range.");
            }

            if (level == 0)
            {
                rows++;
            }
            else
            {
                if (entry == 0)
                {
                    throw new FormatException("The first entry must start a row.");
                }

                var threshold = repeatedAncestorDefinitionLevels[(int)level - 1];
                if (definition[entry] < threshold || definition[entry - 1] < threshold)
                {
                    throw new FormatException("Continuation crosses an absent repeated ancestor.");
                }
            }
        }

        if (rows != rowCount)
        {
            throw new FormatException("Logical row count differs from its declaration.");
        }
    }
}
