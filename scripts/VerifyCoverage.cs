#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include CoverageGate.cs

using ReactiveDB.Verification;

const int maximumArguments = 2;

if (args.Length is < 1 or > maximumArguments)
{
    throw new ArgumentException("Supply the coverage report path and optional project name.");
}

var result = CoverageGate.Verify(args[0], args.Length == maximumArguments ? args[1] : "ReactiveDB");

await Console.Out.WriteLineAsync(result);
