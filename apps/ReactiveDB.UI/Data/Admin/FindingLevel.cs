// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Importance of a remark about a source.</summary>
internal enum FindingLevel
{
    /// <summary>Good to know.</summary>
    Note = 0,

    /// <summary>Should be looked at.</summary>
    Warning = 1,

    /// <summary>Needs attention now.</summary>
    Danger = 2,
}
