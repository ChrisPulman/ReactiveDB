// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>A reference between two tables of a <see cref="ModelGraph"/>.</summary>
/// <param name="From">Position of the referring table.</param>
/// <param name="To">Position of the referenced table.</param>
/// <param name="Key">Foreign key.</param>
internal sealed record ModelLink(int From, int To, ForeignKeyModel Key);
