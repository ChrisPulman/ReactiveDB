// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>One line received from the guest acknowledgement channel.</summary>
/// <param name="Position">Number of log entries received before the line.</param>
/// <param name="Line">Guest record, such as <c>ACK version id</c>.</param>
internal readonly record struct GuestEvent(int Position, string Line);
