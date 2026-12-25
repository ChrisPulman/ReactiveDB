// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Actions that an editor delegates to its owner.</summary>
/// <param name="Import">Opens the import dialog.</param>
/// <param name="Export">Exports a query.</param>
/// <param name="Inspect">Shows the name and complete text of a value.</param>
internal sealed record QueryActions(Action Import, Action<QueryView> Export, Action<string, string> Inspect);
