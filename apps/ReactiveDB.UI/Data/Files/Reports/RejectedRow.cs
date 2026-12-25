// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>A line of a text file that does not fit the columns.</summary>
/// <param name="Record">Number of the record, counted from the first line that is read.</param>
/// <param name="Field">Number of the field with the problem.</param>
/// <param name="Reason">What is wrong.</param>
/// <param name="Text">Fields of the record.</param>
internal sealed record RejectedRow(long Record, long Field, string Reason, string Text);
