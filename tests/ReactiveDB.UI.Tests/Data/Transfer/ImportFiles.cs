// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Imports small files in tests.</summary>
internal static class ImportFiles
{
    /// <summary>Writes a file and reads its first rows.</summary>
    /// <param name="directory">Directory.</param>
    /// <param name="name">Name of the file.</param>
    /// <param name="text">Content.</param>
    /// <returns>Rows.</returns>
    internal static async Task<RawRows> ReadAsync(TemporaryDirectory directory, string name, string text)
    {
        var path = directory.File(name);
        await File.WriteAllTextAsync(path, text);
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        return await source.Items[0].OpenAsync(new(source.Items[0].Text), CancellationToken.None);
    }

    /// <summary>Describes an import with the suggested columns.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="session">Destination.</param>
    /// <param name="item">Table.</param>
    /// <param name="mode">How the rows are stored.</param>
    /// <returns>Import.</returns>
    internal static async Task<ImportPlan> PlanAsync(RawRows rows, IDataSession session, CatalogItem item, ImportMode mode)
    {
        if (mode is ImportMode.Create)
        {
            return new(rows, ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, TransferSource.ProviderOf(session)), session, item, mode, CultureInfo.InvariantCulture);
        }

        var table = await session.DescribeAsync(item, CancellationToken.None);
        return new(rows, ImportMapping.ForExisting(rows, table), session, item, mode, CultureInfo.InvariantCulture) { Table = table };
    }

    /// <summary>Runs an import without a progress display.</summary>
    /// <param name="plan">Import.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<ImportResult> RunAsync(ImportPlan plan) => ImportRun.RunAsync(plan, new Progress<WorkProgress>(), CancellationToken.None);
}
