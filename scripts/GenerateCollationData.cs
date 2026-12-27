#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include CollationCompiler.cs
#:include CollationTailoring.cs
#:include ../src/ReactiveDB/UnicodeCanonical.cs
#:include ../src/ReactiveDB/UnicodeCanonicalData.cs

using System.Security.Cryptography;
using ReactiveDB.Generation;

// Compiles the CLDR root collation and the supported tailorings into the embedded collation table:
// dotnet run --file scripts/GenerateCollationData.cs -- <allkeys_CLDR.txt> <folder of CLDR collation XML files> [output file]
const int withOutput = 3;

if (args.Length is < withOutput - 1 or > withOutput)
{
    throw new ArgumentException("Supply allkeys_CLDR.txt, the folder of collation XML files and an optional output file.");
}

var output = args.Length == withOutput ? args[^1] : Path.Combine("src", "ReactiveDB", "Generated", "Collations.generated.bin");

var data = CollationCompiler.Generate(args[0], args[1]);

await File.WriteAllBytesAsync(output, data);

await Console.Out.WriteLineAsync($"Wrote {output} ({data.Length:N0} bytes, SHA-256 {Convert.ToHexString(SHA256.HashData(data))}).");
