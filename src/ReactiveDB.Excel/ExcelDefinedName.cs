// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A workbook definition. Discovery never evaluates its expression.</summary>
/// <param name="Name">Identifier in its original case.</param>
/// <param name="Expression">Stored definition, including any sheet qualifier.</param>
/// <param name="Scope">Worksheet owning a local definition, or null for a workbook definition.</param>
/// <param name="IsHidden">Whether the workbook marks the definition hidden.</param>
[System.Diagnostics.DebuggerDisplay("{Name} = {Expression}")]
public sealed record ExcelDefinedName(string Name, string Expression, string? Scope, bool IsHidden)
{
    /// <summary>Recognizes a sheet-qualified absolute cell or rectangle without opening a workbook.</summary>
    /// <param name="sheetName">Unescaped worksheet name, or empty on failure.</param>
    /// <param name="range">Absolute A1 address, or empty on failure.</param>
    /// <returns>True for a static range supported by the range reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool TryGetRange(out string sheetName, out string range) =>
        ExcelDefinedRange.TryParse(Expression, out sheetName, out range);

    /// <summary>Streams the referenced cells from a caller-owned workbook positioned at its beginning.</summary>
    /// <param name="stream">Workbook stream, left open.</param>
    /// <param name="cancellationToken">Cancellation during range enumeration.</param>
    /// <returns>Rows padded to the width of the rectangle.</returns>
    /// <exception cref="NotSupportedException">The expression is not a static sheet-qualified absolute range.</exception>
    /// <exception cref="InvalidDataException">The range has more than 16,777,216 cells.</exception>
    public IAsyncEnumerable<object?[]> ReadRangeAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!TryGetRange(out var sheet, out var range))
        {
            throw new NotSupportedException("A defined range requires one sheet-qualified absolute cell or rectangle.");
        }

        _ = ExcelRectangle.Parse(range).Stored();
        return ExcelWorkbook.ReadRangeAsync(stream, range, sheet, cancellationToken);
    }
}
