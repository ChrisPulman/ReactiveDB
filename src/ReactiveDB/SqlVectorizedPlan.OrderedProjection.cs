// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Projects computed values over an already ordered result page.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Evaluates computed projections in bounded batches while preserving page order.</summary>
    /// <typeparam name="T">Bound source row type.</typeparam>
    /// <param name="projector">Bound output selectors.</param>
    /// <param name="conversions">Optional set operand conversions.</param>
    /// <param name="page">Already filtered and ordered records.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Independently owned projected rows in page order.</returns>
    internal IEnumerable<IReadOnlyDictionary<string, object?>> ProjectPage<T>(
        SqlRowProjector<T> projector,
        Func<object, object?>?[]? conversions,
        SqlRecord[] page,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var computed = CreateBatch();
        using var scan = new SqlVectorizedScan([.. _columns]);
        for (var start = 0; start < page.Length; start += scan.Count)
        {
            token.ThrowIfCancellationRequested();
            scan.LoadPage(page, start);
            computed!.Evaluate(scan, token);
            for (var physical = 0; physical < scan.Count; physical++)
            {
                token.ThrowIfCancellationRequested();
                yield return projector.ProjectScan((T)(object)page[start + physical], conversions, computed, physical);
            }
        }
    }
}
