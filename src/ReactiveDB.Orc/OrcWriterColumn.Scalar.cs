// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Encodes a single ORC column into stripe streams.</summary>
internal sealed partial class OrcWriterColumn
{
    /// <summary>Encodes one non-null scalar using its declared physical type.</summary>
    /// <param name="value">Exact CLR representation of the column value.</param>
    /// <exception cref="InvalidDataException">The value does not match the declared column type.</exception>
    private void WriteScalar(object value)
    {
        switch (_column.Kind, value)
        {
            case (OrcColumnKind.Boolean, bool boolean):
            {
                    _data.Bit(boolean);
                    break;
            }

            case (OrcColumnKind.Byte, sbyte number):
            {
                    _data.Byte(unchecked((byte)number));
                    break;
            }

            case (OrcColumnKind.Short, short number):
            {
                    _data.Signed(number);
                    break;
            }

            case (OrcColumnKind.Int, int number):
            {
                    _data.Signed(number);
                    break;
            }

            case (OrcColumnKind.Long, long number):
            {
                    _data.Signed(number);
                    break;
            }

            case (OrcColumnKind.Float, float number):
            {
                    WriteFloat(number);
                    break;
            }

            case (OrcColumnKind.Double, double number):
            {
                    WriteDouble(number);
                    break;
            }

            default:
            {
                    WriteOtherScalar(value);
                    break;
            }
        }
    }

    /// <summary>Encodes variable-width and logical scalar values.</summary>
    /// <param name="value">Exact CLR representation of the column value.</param>
    /// <exception cref="InvalidDataException">The value does not match the declared column type.</exception>
    private void WriteOtherScalar(object value)
    {
        switch (_column.Kind, value)
        {
            case (OrcColumnKind.String, string text):
            {
                    _secondary.Unsigned((ulong)_data.Text(text));
                    break;
            }

            case (OrcColumnKind.Binary, byte[] bytes):
            {
                    _data.Raw(bytes);
                    _secondary.Unsigned((ulong)bytes.Length);
                    break;
            }

            case (OrcColumnKind.Date, DateOnly date):
            {
                    _data.Signed(date.DayNumber - DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber);
                    break;
            }

            case (OrcColumnKind.Decimal, OrcDecimal number):
            {
                    WriteDecimal(number);
                    break;
            }

            case (OrcColumnKind.Timestamp or OrcColumnKind.TimestampInstant, OrcTimestamp timestamp):
            {
                    WriteTimestamp(timestamp);
                    break;
            }

            default:
            {
                    throw new InvalidDataException("ORC value does not match its declared column type.");
            }
        }
    }

    /// <summary>Writes the exact little-endian single-precision representation.</summary>
    /// <param name="value">Floating-point value.</param>
    private void WriteFloat(float value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        _data.Raw(bytes);
    }

    /// <summary>Writes the exact little-endian double-precision representation.</summary>
    /// <param name="value">Floating-point value.</param>
    private void WriteDouble(double value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
        _data.Raw(bytes);
    }
}
