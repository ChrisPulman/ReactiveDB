// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Features.Guides.Tasks;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Lists every task.</summary>
internal static class GuideCatalog
{
    /// <summary>Gets the tasks in the order of their topics.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        .. PivotTasks.All,
        .. StatisticTasks.All,
        .. WindowTasks.All,
        .. DateTasks.All,
        .. TextTasks.All,
        .. DocumentTasks.All,
        .. PlaceTasks.All,
        .. StructureTasks.All,
        .. ChangeTasks.All,
        .. RemoveTasks.All,
    ];

    /// <summary>Lists the tasks that a source can perform.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The tasks.</returns>
    internal static List<GuideTask> For(GuideSource source)
    {
        var tasks = new List<GuideTask>(All.Count);
        foreach (var task in All)
        {
            if (task.Suits(source))
            {
                tasks.Add(task);
            }
        }

        return tasks;
    }

    /// <summary>Finds a task.</summary>
    /// <param name="id">Identity.</param>
    /// <returns>The task, or null.</returns>
    internal static GuideTask? Find(string id)
    {
        foreach (var task in All)
        {
            if (task.Id == id)
            {
                return task;
            }
        }

        return null;
    }
}
