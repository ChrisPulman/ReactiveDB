// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Creates the functions of an extension when SQL LOAD activates it.</summary>
/// <param name="context">Services granted by the host.</param>
/// <param name="cancellationToken">Cancels the activation before its functions become visible.</param>
/// <returns>Functions whose names equal the declared exports.</returns>
public delegate ValueTask<ApplicationExtensionServices> ApplicationExtensionActivator(ExtensionActivationContext context, CancellationToken cancellationToken);
