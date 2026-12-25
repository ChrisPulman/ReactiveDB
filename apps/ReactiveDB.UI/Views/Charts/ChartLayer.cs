// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws one layer of a chart. The marks stay as they are while only the layer of the selection changes.</summary>
/// <param name="paint">Draws the content.</param>
internal sealed class ChartLayer(Action<DrawingContext> paint) : Control
{
    /// <inheritdoc/>
    public override void Render(DrawingContext context) => paint(context);
}
