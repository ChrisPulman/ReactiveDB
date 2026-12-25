// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A column whose rows are moved, with the rules for its values.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Format">Rules for the values.</param>
internal sealed record TransferColumn(string Name, ColumnFormat Format);
