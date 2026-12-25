// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>A request to change a cell.</summary>
/// <param name="Row">Row.</param>
/// <param name="Column">Column of the result.</param>
/// <param name="Text">First typed characters, which replace the value, or null to edit the present value.</param>
internal readonly record struct GridEdit(int Row, int Column, string? Text);
