// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;
using Avalonia.Styling;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks that the colors of charts can be told apart by everybody.</summary>
public sealed class ChartColorTests
{
    /// <summary>Smallest contrast between a mark and its background.</summary>
    private const double SmallestContrast = 3;

    /// <summary>Smallest perceived distance of neighbors with a color vision deficiency.</summary>
    private const double SmallestDistance = 8;

    /// <summary>Smallest perceived distance of neighbors with full color vision.</summary>
    private const double SmallestNormalDistance = 15;

    /// <summary>Number of parts of a color.</summary>
    private const int Parts = 3;

    /// <summary>Complete protanopia by Machado, Oliveira and Fernandes.</summary>
    private static readonly double[] Protan = [0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998];

    /// <summary>Complete deuteranopia by Machado, Oliveira and Fernandes.</summary>
    private static readonly double[] Deutan = [0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881];

    /// <summary>Full color vision.</summary>
    private static readonly double[] Normal = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    /// <summary>Brightness of red, green and blue light.</summary>
    private static readonly double[] Brightness = [0.2126, 0.7152, 0.0722];

    /// <summary>Response of the three receptors in the OKLab space.</summary>
    private static readonly double[] Receptors = [0.4122214708, 0.5363325363, 0.0514459929, 0.2119034982, 0.6806995451, 0.1073969566, 0.0883024619, 0.2817188376, 0.6299787005];

    /// <summary>Lightness and color axes of the OKLab space.</summary>
    private static readonly double[] Axes = [0.2104542553, 0.7936177850, -0.0040720468, 1.9779984951, -2.4285922050, 0.4505937099, 0.0259040371, 0.7827717662, -0.8086757660];

    /// <summary>Neighbors stay distinguishable and every color stands out from the surface in both themes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColorsAreDistinguishable() => Interface.RunAsync(static async _ =>
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var theme = ChartTheme.For(variant);
            for (var index = 0; index < theme.Series.Length; index++)
            {
                var color = theme.Series[index];
                var next = theme.Series[(index + 1) % theme.Series.Length];
                await Assert.That(Contrast(color, theme.Surface)).IsGreaterThanOrEqualTo(SmallestContrast);
                await Assert.That(Distance(color, next, Normal)).IsGreaterThanOrEqualTo(SmallestNormalDistance);
                await Assert.That(Distance(color, next, Protan)).IsGreaterThanOrEqualTo(SmallestDistance);
                await Assert.That(Distance(color, next, Deutan)).IsGreaterThanOrEqualTo(SmallestDistance);
            }

            await Assert.That(Contrast(theme.High, theme.Surface)).IsGreaterThanOrEqualTo(SmallestContrast);
        }
    });

    /// <summary>Computes the contrast of two colors.</summary>
    /// <param name="first">First color.</param>
    /// <param name="second">Second color.</param>
    /// <returns>A ratio between 1 and 21.</returns>
    private static double Contrast(Color first, Color second)
    {
        const double flare = 0.05;
        var (one, two) = (Multiply(Brightness, Light(first))[0], Multiply(Brightness, Light(second))[0]);
        return (Math.Max(one, two) + flare) / (Math.Min(one, two) + flare);
    }

    /// <summary>Measures the perceived distance of two colors in the OKLab space.</summary>
    /// <param name="first">First color.</param>
    /// <param name="second">Second color.</param>
    /// <param name="vision">Matrix of a color vision.</param>
    /// <returns>The distance times 100.</returns>
    private static double Distance(Color first, Color second, double[] vision)
    {
        const double scale = 100;
        var (one, two) = (Lab(first, vision), Lab(second, vision));
        var sum = 0D;
        for (var part = 0; part < Parts; part++)
        {
            sum += (one[part] - two[part]) * (one[part] - two[part]);
        }

        return scale * Math.Sqrt(sum);
    }

    /// <summary>Converts a color to the OKLab space.</summary>
    /// <param name="color">Color.</param>
    /// <param name="vision">Matrix of a color vision.</param>
    /// <returns>Lightness and the two color axes.</returns>
    private static double[] Lab(Color color, double[] vision)
    {
        var seen = Array.ConvertAll(Multiply(vision, Light(color)), static part => Math.Clamp(part, 0, 1));
        return Multiply(Axes, Array.ConvertAll(Multiply(Receptors, seen), Math.Cbrt));
    }

    /// <summary>Converts a color to amounts of light.</summary>
    /// <param name="color">Color.</param>
    /// <returns>Red, green and blue.</returns>
    private static double[] Light(Color color)
    {
        return [Part(color.R), Part(color.G), Part(color.B)];

        static double Part(byte value)
        {
            const double limit = 0.04045;
            const double slope = 12.92;
            const double offset = 0.055;
            const double exponent = 2.4;
            var part = value / (double)byte.MaxValue;
            return part <= limit ? part / slope : Math.Pow((part + offset) / (1 + offset), exponent);
        }
    }

    /// <summary>Multiplies a matrix with a vector.</summary>
    /// <param name="matrix">Rows of the matrix.</param>
    /// <param name="vector">Vector.</param>
    /// <returns>One number for each row.</returns>
    private static double[] Multiply(double[] matrix, double[] vector)
    {
        var result = new double[matrix.Length / Parts];
        for (var index = 0; index < matrix.Length; index++)
        {
            result[index / Parts] += matrix[index] * vector[index % Parts];
        }

        return result;
    }
}
