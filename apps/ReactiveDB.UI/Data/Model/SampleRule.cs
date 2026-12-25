// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>How a column is filled.</summary>
/// <param name="Kind">How values are made.</param>
/// <param name="Setting">First number, range or list, such as 1 to 100.</param>
/// <param name="EmptyShare">Percent of rows without a value.</param>
internal sealed record SampleRule(SampleKind Kind, string Setting = "", int EmptyShare = 0);
