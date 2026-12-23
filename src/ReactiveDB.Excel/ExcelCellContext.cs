// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Shared read-only data for a workbook scan.</summary>
/// <param name="Shared">String table.</param>
/// <param name="Formats">Indexed numeric formats or null for raw reads.</param>
/// <param name="Date1904">Whether serial zero is January 1, 1904.</param>
internal sealed record ExcelCellContext(string[] Shared, ExcelTemporalKind[]? Formats, bool Date1904)
{
    /// <summary>Resolves a nonnegative style or format identifier.</summary>
    /// <param name="text">Identifier text.</param>
    /// <returns>Parsed identifier.</returns>
    /// <exception cref="InvalidDataException">The workbook contains invalid temporal metadata or values.</exception>
    internal static int Identifier(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? index
            : throw new InvalidDataException("Invalid style identifier.");

    /// <summary>Applies a cell's numeric style if temporal decoding is requested.</summary>
    /// <param name="cell">Cell element.</param>
    /// <param name="text">Numeric cell text.</param>
    /// <returns>Typed or unchanged numeric value.</returns>
    /// <exception cref="InvalidDataException">The workbook contains invalid temporal metadata or values.</exception>
    internal object Numeric(XElement cell, string text)
    {
        if (Formats is null)
        {
            return ExcelWorkbook.Number(text);
        }

        var index = Identifier((string?)cell.Attribute("s") ?? "0");
        if (index >= Formats.Length)
        {
            throw new InvalidDataException("Invalid cell format index.");
        }

        var kind = Formats[index];
        if (kind == ExcelTemporalKind.Number)
        {
            return ExcelWorkbook.Number(text);
        }

        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial)
            ? ExcelSerial.Decode(serial, kind, Date1904)
            : throw new InvalidDataException("Temporal serial is outside the supported range.");
    }
}
