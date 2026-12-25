// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Identities of the sections about the administration of a source, beside <see cref="Shell.SectionIds.Overview"/>.</summary>
internal static class AdminSections
{
    /// <summary>Tables, indexes and space.</summary>
    internal const string Storage = "storage";

    /// <summary>Sessions, locks and running work.</summary>
    internal const string Activity = "activity";

    /// <summary>Backups of a file.</summary>
    internal const string Backups = "backups";

    /// <summary>Earlier versions and snapshots.</summary>
    internal const string Versions = "versions";

    /// <summary>Settings and extensions.</summary>
    internal const string Settings = "settings";

    /// <summary>Accounts and rights.</summary>
    internal const string Access = "access";
}
