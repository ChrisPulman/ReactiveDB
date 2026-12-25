// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Finds the source of a stored script. Databases in memory share one location, so that only their names tell them apart.</summary>
internal static class ScriptSource
{
    /// <summary>Reports whether a script was written for a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="location">Stored location.</param>
    /// <param name="name">Stored name.</param>
    /// <returns>Whether both are the same source.</returns>
    internal static bool Is(IDataSession session, string location, string name) => session.Location == location && (!SourceList.IsMemory(session) || session.Name == name);

    /// <summary>Finds the open source of a script.</summary>
    /// <param name="sources">Open sources.</param>
    /// <param name="location">Stored location.</param>
    /// <param name="name">Stored name.</param>
    /// <returns>The source, or null.</returns>
    internal static IDataSession? Find(SourceList sources, string location, string name)
    {
        foreach (var session in sources.Items)
        {
            if (Is(session, location, name))
            {
                return session;
            }
        }

        return null;
    }
}
