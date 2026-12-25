// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Texts of a list with a search.</summary>
/// <param name="Search">Accessible name of the search.</param>
/// <param name="Hint">What is searched.</param>
/// <param name="List">Accessible name of the list.</param>
/// <param name="Unit">Name of one entry, such as "function".</param>
/// <param name="Missing">Explains that nothing was found.</param>
internal sealed record SearchTexts(string Search, string Hint, string List, string Unit, string Missing);
