// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media.Imaging;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Creates pictures of a chart.</summary>
internal static class ChartExport
{
    /// <summary>Pixels for each unit of length, so that a picture stays sharp on dense displays and paper.</summary>
    private const int Density = 2;

    /// <summary>Dots per inch of a picture without scaling.</summary>
    private const int Resolution = 96;

    /// <summary>Draws a chart into a picture.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="frame">Size, title and visible part.</param>
    /// <param name="theme">Colors.</param>
    /// <returns>The picture. The caller disposes it.</returns>
    internal static RenderTargetBitmap Bitmap(ChartModel model, ChartFrame frame, ChartTheme theme)
    {
        var size = new PixelSize((int)Math.Ceiling(frame.Size.Width * Density), (int)Math.Ceiling(frame.Size.Height * Density));
        var bitmap = new RenderTargetBitmap(size, new(Resolution, Resolution));
        using var context = bitmap.CreateDrawingContext(true);

        // A bitmap with a higher resolution would lose its scale after the first clipped area.
        using var scale = context.PushTransform(Matrix.CreateScale(Density, Density));
        ChartPainter.Paint(new DrawingCanvas(context), new(model, frame), theme);
        return bitmap;
    }

    /// <summary>Writes a chart as a picture file.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="frame">Size, title and visible part.</param>
    /// <param name="theme">Colors.</param>
    /// <returns>Content of a PNG file.</returns>
    internal static byte[] Png(ChartModel model, ChartFrame frame, ChartTheme theme)
    {
        using var bitmap = Bitmap(model, frame, theme);
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    /// <summary>Writes a chart as scalable vector graphics.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="frame">Size, title and visible part.</param>
    /// <param name="theme">Colors.</param>
    /// <returns>XML text.</returns>
    internal static string Svg(ChartModel model, ChartFrame frame, ChartTheme theme)
    {
        var canvas = new SvgCanvas();
        ChartPainter.Paint(canvas, new(model, frame), theme);
        return canvas.Finish(frame.Size, ChartInfo.Describe(model));
    }
}
