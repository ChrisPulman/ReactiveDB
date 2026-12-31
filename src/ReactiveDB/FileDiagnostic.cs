// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Safe context for a text input failure in <see cref="Exception.Data"/> under the key <c>FileDiagnostic</c>.</summary>
/// <param name="Code">Stable failure category.</param>
/// <param name="File">Root-relative name, remote placeholder or empty for a caller stream.</param>
/// <param name="RecordNumber">One-based logical record, or zero before a record is available.</param>
/// <param name="PhysicalLine">One-based physical line when known.</param>
/// <param name="Location">One-based CSV field number or JSON path.</param>
/// <param name="ByteOffset">Zero-based byte offset when available.</param>
[System.Diagnostics.DebuggerDisplay("{Code} {File} record {RecordNumber} at {Location}")]
public sealed record FileDiagnostic(string Code, string File, long RecordNumber, long? PhysicalLine, string Location, long? ByteOffset = null)
{
    /// <summary>Gets a fully masked excerpt. No source text is retained.</summary>
    public string Excerpt { get; } = "[redacted]";

    /// <summary>Describes a recoverable CSV failure.</summary>
    /// <param name="file">Portable name.</param>
    /// <param name="reject">Rejected field.</param>
    /// <param name="line">Physical line.</param>
    /// <returns>Masked diagnostic.</returns>
    internal static FileDiagnostic CsvError(string file, CsvReject reject, long? line) =>
        new(SqlRejectScan.Code(reject.Reason), file, reject.RecordNumber, line, reject.FieldNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Preserves the original exception type and message.</summary>
    /// <param name="exception">Input failure.</param>
    internal void Attach(Exception exception) => exception.Data[nameof(FileDiagnostic)] = this;
}
