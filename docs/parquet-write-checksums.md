# Optional Parquet page checksums

Pass true as writePageChecksums to the codec overload of Parquet.WriteAsync to emit CRC32 field 4 over each stored page body, after compression. Existing overloads omit checksums. Signed negative i32 values preserve the complete unsigned CRC32 bit pattern. Readers reject corrupted page bodies.
