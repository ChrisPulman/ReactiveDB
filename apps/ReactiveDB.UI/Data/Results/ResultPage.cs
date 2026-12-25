// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Location of consecutive encoded rows.</summary>
/// <param name="First">First row.</param>
/// <param name="Rows">Number of rows.</param>
/// <param name="Length">Encoded bytes.</param>
/// <param name="Address">Position given by <see cref="ResultStorage"/>.</param>
internal readonly record struct ResultPage(int First, int Rows, int Length, long Address);
