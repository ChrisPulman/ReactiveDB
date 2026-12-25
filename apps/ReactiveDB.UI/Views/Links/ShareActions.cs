// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Links;

/// <summary>Actions of the lists of a shared database.</summary>
/// <param name="Operations">Actions for operations.</param>
/// <param name="Clients">Actions for clients.</param>
/// <param name="Activity">Actions for requests.</param>
/// <param name="Certificates">Actions for certificates.</param>
internal sealed record ShareActions(LinkAction[] Operations, LinkAction[] Clients, LinkAction[] Activity, LinkAction[] Certificates);
