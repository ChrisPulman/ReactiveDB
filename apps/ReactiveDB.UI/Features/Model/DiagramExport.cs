// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Saves diagrams as images.</summary>
internal static class DiagramExport
{
    /// <summary>Scale of a small diagram, so that its text stays sharp in documents.</summary>
    private const double Sharpness = 2;

    /// <summary>Most pixels of an image, which limits the memory to 100 MiB.</summary>
    private const double MaximumPixels = 25_000_000;

    /// <summary>Longest side of an image that common programs open.</summary>
    private const double MaximumSide = 16_000;

    /// <summary>Space around the tables.</summary>
    private const double Margin = 72;

    /// <summary>Description of the work.</summary>
    private static readonly WorkRequest Request = new("Saving the diagram") { Loss = WorkRequest.Repeat };

    /// <summary>Saves a scalable image.</summary>
    /// <param name="pane">Diagram.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task SaveSvgAsync(DiagramPane pane)
    {
        if (await ChooseAsync(pane, ("SVG image", ".svg")) is { } path)
        {
            await SaveSvgAsync(pane, path);
        }
    }

    /// <summary>Saves a scalable image to a file.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="path">File.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task SaveSvgAsync(DiagramPane pane, string path)
    {
        var (shell, subject) = (pane.Subject.Shell, pane.Subject);
        var (scene, fonts, style) = (pane.Canvas.Scene!.Copy(), pane.Canvas.Fonts, DiagramSvg.Style(pane.Canvas.Colors));
        var title = $"Tables of {subject.Item?.Name ?? subject.Session.Name}";
        var (succeeded, _) = await shell.Work.RunAsync(Request, async (_, token) =>
        {
            await TextFile.WriteAsync(path, writer => writer.WriteAsync(DiagramSvg.Write(scene, fonts, style, title)), token).ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            shell.Work.Report($"Saved the diagram to {path}");
        }
    }

    /// <summary>Saves an image made of pixels.</summary>
    /// <param name="pane">Diagram.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task SavePngAsync(DiagramPane pane)
    {
        if (await ChooseAsync(pane, ("PNG image", ".png")) is { } path)
        {
            await SavePngAsync(pane, path);
        }
    }

    /// <summary>Saves an image made of pixels to a file.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="path">File.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task SavePngAsync(DiagramPane pane, string path)
    {
        // Drawing uses colors and texts of the interface thread. Only the compression and the file belong to a worker.
        using var image = Render(pane.Canvas, out var scale);
        var work = pane.Subject.Shell.Work;
        var (succeeded, _) = await work.RunAsync(Request, async (_, token) =>
        {
            await AtomicFile.ReplaceAsync(path, Save, token).ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            work.Report(scale < 1
                ? $"Saved the diagram to {path} at {scale.ToString("P0", System.Globalization.CultureInfo.CurrentCulture)} of its size. An SVG image keeps every detail."
                : $"Saved the diagram to {path}");
        }

        Task Save(string file)
        {
            image.Save(file, new PngBitmapEncoderOptions());
            return Task.CompletedTask;
        }
    }

    /// <summary>Draws the whole diagram.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <param name="scale">Receives the scale, which is smaller for large diagrams.</param>
    /// <returns>The image.</returns>
    internal static RenderTargetBitmap Render(DiagramCanvas canvas, out double scale)
    {
        var scene = canvas.Scene!;
        var area = scene.Bounds.Inflate(Margin);
        scale = Math.Min(Sharpness, Math.Min(MaximumSide / Math.Max(area.Width, area.Height), Math.Sqrt(MaximumPixels / (area.Width * area.Height))));
        var size = new PixelSize((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale));
        var image = new RenderTargetBitmap(size);
        using var painter = new DiagramPainter(canvas.Fonts);
        using var context = image.CreateDrawingContext();
        var colors = canvas.Colors;
        context.FillRectangle(colors.Background ?? Brushes.White, new(size.ToSize(1)));
        using (context.PushTransform(Matrix.CreateTranslation(-area.X, -area.Y) * Matrix.CreateScale(scale, scale)))
        {
            painter.Draw(context, scene, colors, DiagramHighlight.None, area, scale);
        }

        return image;
    }

    /// <summary>Asks for a file.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="type">Kind of the file.</param>
    /// <returns>The file, or null when there is nothing to save or the user canceled.</returns>
    private static async Task<string?> ChooseAsync(DiagramPane pane, (string Name, string Extension) type)
    {
        if (pane.Canvas.Scene is not { } scene)
        {
            pane.Refuse();
            return null;
        }

        return scene.Boxes.Count == 0 ? null : await pane.Subject.Shell.Files.SaveAsync("Save the diagram", pane.Subject.FileName, type);
    }
}
