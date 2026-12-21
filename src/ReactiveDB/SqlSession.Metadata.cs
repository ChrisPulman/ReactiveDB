// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Snapshots connection-local prepared statement definitions.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Copies registered statement metadata while holding the session gate.</summary>
    /// <param name="token">Cancellation before copying each definition.</param>
    /// <returns>Independent metadata rows sorted by statement name.</returns>
    internal object?[][] PreparedMetadata(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_sessionGate)
        {
            if (_prepared is null)
            {
                return [];
            }

            var names = new List<string>(_prepared.Keys);
            names.Sort(StringComparer.Ordinal);
            var rows = new object?[names.Count][];
            for (var index = 0; index < names.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var name = names[index];
                var prepared = _prepared[name];
                rows[index] = [name, prepared.Sql, prepared.Template.ParameterCount, prepared.ParameterTypes, null];
            }

            return rows;
        }
    }
}
