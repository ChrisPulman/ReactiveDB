// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Reads one value.</summary>
/// <param name="reader">Reader positioned after the type of the value.</param>
/// <returns>The value.</returns>
internal delegate object? CellRead(ref CellReader reader);
