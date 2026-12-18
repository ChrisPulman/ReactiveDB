// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Running;

using ReactiveDB.Benchmarks.EndToEnd;

if (args is ["--verify-end-to-end"])
{
    await EndToEndVerifier.RunAsync(Console.OpenStandardOutput()).ConfigureAwait(false);
    return;
}

_ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
