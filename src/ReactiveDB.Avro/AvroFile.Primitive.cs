// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Writes a primitive value with its exact required CLR type.</summary>
    /// <param name="output">Destination for encoded bytes.</param>
    /// <param name="type">Avro primitive type name.</param>
    /// <param name="value">Value to encode.</param>
    /// <exception cref="InvalidDataException">The type is unsupported or the value has an incompatible CLR type.</exception>
    private static void WritePrimitive(Stream output, string type, object? value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(double)];
        switch (type)
        {
            case "null" when value is null:
            {
                return;
            }

            case "boolean" when value is bool boolean:
            {
                output.WriteByte(boolean ? (byte)1 : (byte)0);
                return;
            }

            case "int" when value is int integer:
            {
                WriteLong(output, integer);
                return;
            }

            case "long" when value is long integer:
            {
                WriteLong(output, integer);
                return;
            }

            case "float" when value is float single:
            {
                BinaryPrimitives.WriteInt32LittleEndian(buffer, BitConverter.SingleToInt32Bits(single));
                output.Write(buffer[..sizeof(float)]);
                return;
            }

            case "double" when value is double number:
            {
                BinaryPrimitives.WriteInt64LittleEndian(buffer, BitConverter.DoubleToInt64Bits(number));
                output.Write(buffer);
                return;
            }

            default:
            {
                WriteVariable(output, type, value);
                return;
            }
        }
    }

    /// <summary>Encodes variable-width binary or text fields.</summary>
    /// <param name="output">Block buffer.</param>
    /// <param name="type">Avro type.</param>
    /// <param name="value">Binary or text field.</param>
    /// <exception cref="InvalidDataException">The field does not match the schema.</exception>
    private static void WriteVariable(Stream output, string type, object? value)
    {
        switch (type)
        {
            case "bytes" when value is byte[] bytes:
            {
                WriteBytes(output, bytes);
                return;
            }

            case "string" when value is string text:
            {
                WriteString(output, text);
                return;
            }

            default:
                throw new InvalidDataException($"Value does not match Avro primitive type '{type}'.");
        }
    }
}
