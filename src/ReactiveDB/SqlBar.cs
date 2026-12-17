// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Renders a proportional Unicode bar.</summary>
internal static class SqlBar
{
    /// <summary>Binds the bar function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound function.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        const int required = 3;
        const int optional = 4;
        const double defaultWidth = 80;
        if (args.Count is not (required or optional))
        {
            throw new FormatException("BAR requires three or four arguments.");
        }

        return row =>
        {
            var value = args[0](row);
            var min = args[1](row);
            var max = args[2](row);
            var width = args.Count == optional ? args[required](row) : defaultWidth;
            return value is null || min is null || max is null || width is null ? null : Render(
                Convert.ToDouble(value, CultureInfo.InvariantCulture),
                Convert.ToDouble(min, CultureInfo.InvariantCulture),
                Convert.ToDouble(max, CultureInfo.InvariantCulture),
                Convert.ToDouble(width, CultureInfo.InvariantCulture));
        };
    }

    /// <summary>Draws full and fractional blocks with space padding.</summary>
    /// <param name="value">Value.</param>
    /// <param name="min">Minimum.</param>
    /// <param name="max">Maximum.</param>
    /// <param name="maxWidth">Maximum width.</param>
    /// <returns>Bar.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Invalid width.</exception>
    private static string Render(double value, double min, double max, double maxWidth)
    {
        const int maximumWidth = 1000;
        const int blocks = 8;
        if (!double.IsFinite(maxWidth) || maxWidth < 1 || maxWidth > maximumWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(maxWidth));
        }

        var width = Width(value, min, max, maxWidth);
        if (!double.IsFinite(width))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        var eighths = (int)(width * blocks);
        var full = eighths / blocks;
        var partial = eighths % blocks;
        return string.Create(Math.Max((int)maxWidth, full + (partial == 0 ? 0 : 1)), (full, partial), static (output, state) =>
        {
            output.Fill(' ');
            output[..state.full].Fill('█');
            if (state.partial != 0)
            {
                output[state.full] = " ▏▎▍▌▋▊▉"[state.partial];
            }
        });
    }

    /// <summary>Calculates the bounded width.</summary>
    /// <param name="value">Value.</param>
    /// <param name="min">Minimum.</param>
    /// <param name="max">Maximum.</param>
    /// <param name="maxWidth">Maximum width.</param>
    /// <returns>Calculated width.</returns>
    private static double Width(double value, double min, double max, double maxWidth)
    {
        if (double.IsNaN(value) || double.IsNaN(min) || double.IsNaN(max) || value <= min)
        {
            return 0;
        }

        return value >= max ? maxWidth : maxWidth * (value - min) / (max - min);
    }
}
