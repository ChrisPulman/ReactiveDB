// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if !ANDROID && !IOS
using MobileEngine;

const int timeoutSeconds = 60;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

var directory = Path.Combine(Path.GetTempPath(), "ReactiveDB-MobileEngine", Guid.NewGuid().ToString("N"));

await Console.Out.WriteLineAsync((await EngineSmoke.RunAsync(directory, timeout.Token)).AsMemory(), timeout.Token);
#endif
