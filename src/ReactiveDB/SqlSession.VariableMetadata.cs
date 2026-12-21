// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captures session variables for catalog queries.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Copies the explicit variable registry while holding its gate.</summary>
    /// <returns>A stable snapshot of variable names and values.</returns>
    internal KeyValuePair<string, object?>[] VariableSnapshot()
    {
        lock (_sessionGate)
        {
            if (_variables is null)
            {
                return [];
            }

            var entries = new KeyValuePair<string, object?>[_variables.Count];
            ((ICollection<KeyValuePair<string, object?>>)_variables).CopyTo(entries, 0);
            Array.Sort(entries, static (first, second) => StringComparer.OrdinalIgnoreCase.Compare(first.Key, second.Key));
            return entries;
        }
    }
}
