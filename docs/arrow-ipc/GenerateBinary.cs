#:package Apache.Arrow@23.0.0
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

// Independent fixture generator and optional ReactiveDB output validator.
// Copy to an empty directory outside the repository, then run:
// dotnet run --file GenerateBinary.cs -- <fixture directory> [managed stream] [managed file]
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;

var output = args[0];
Directory.CreateDirectory(output);
var schema = new Schema.Builder().Field(f => f.Name("bytes").DataType(BinaryType.Default).Nullable(true)).Build();
byte[] payload = [0, 255, 128, 192, 0, 254];
using var batch = new RecordBatch(schema, [new BinaryArray.Builder().Append(payload).Append(System.Array.Empty<byte>()).AppendNull().Build()], 3);
using var empty = new RecordBatch(schema, [new BinaryArray.Builder().Build()], 0);
using (var stream = File.Create(Path.Combine(output, "binary.arrows")))
using (var writer = new ArrowStreamWriter(stream, schema, leaveOpen: true))
{
    writer.WriteRecordBatch(batch);
    writer.WriteRecordBatch(empty);
    writer.WriteRecordBatch(batch);
    writer.WriteEnd();
}

using (var stream = File.Create(Path.Combine(output, "binary.arrow")))
using (var writer = new ArrowFileWriter(stream, schema, leaveOpen: true))
{
    writer.WriteRecordBatch(batch);
    writer.WriteEnd();
}

for (var index = 1; index < args.Length; index++)
{
    using var stream = File.OpenRead(args[index]);
    using ArrowStreamReader reader = index == 1 ? new ArrowStreamReader(stream) : new ArrowFileReader(stream);
    using var actual = reader.ReadNextRecordBatch();
    var bytes = (BinaryArray)actual.Column(0);
    if (actual.Length != 3 || !bytes.GetBytes(0).SequenceEqual(payload) || bytes.GetBytes(1).Length != 0 || !bytes.IsNull(2))
    {
        throw new InvalidDataException("Binary output disagrees with independent reader.");
    }

    Console.WriteLine($"Validated {args[index]}");
}
