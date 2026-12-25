// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>How the rows of a file are read when the user changes what was detected.</summary>
/// <param name="Text">Options of a text file, or null for other formats.</param>
/// <param name="Range">Cells of a worksheet such as B3:F200, or an empty string for all of them.</param>
internal sealed record ImportReading(TextOptions? Text = null, string Range = "");
