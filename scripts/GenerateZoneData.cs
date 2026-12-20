#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ZoneCompiler.cs

using ReactiveDB.Generation;

// Compiles an extracted IANA tzdata release into the embedded zone table:
// dotnet run --file scripts/GenerateZoneData.cs -- <extracted tzdata folder> [output file]
const int withOutput = 2;

if (args.Length is < 1 or > withOutput)
{
    throw new ArgumentException("Supply the extracted tzdata folder and an optional output file.");
}

var output = args.Length == withOutput ? args[1] : Path.Combine("src", "ReactiveDB", "Generated", "IanaZones.generated.txt");

var text = ZoneCompiler.Generate(args[0]);

await File.WriteAllTextAsync(output, text);

await Console.Out.WriteLineAsync($"Wrote {output} ({text.Length:N0} characters).");
