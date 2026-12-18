// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Test materialization helpers.</summary>
internal static class SpatialJoinTestExtensions
{
    /// <summary>Collects stream rows.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="source">Source rows.</param>
    extension<T>(IEnumerable<T> source)
    {
        /// <summary>Materializes a stream by iteration.</summary>
        /// <returns>The collected rows.</returns>
        internal List<T> Collect()
        {
            var result = new List<T>();
            foreach (var item in source)
            {
                result.Add(item);
            }

            return result;
        }
    }
}
