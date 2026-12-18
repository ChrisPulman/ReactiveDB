# Parquet FLOAT16

FLOAT16 columns decode to System.Half using the stored IEEE little endian bits. Signed zeros, subnormals, infinities and NaN payloads are preserved. Null values remain null. The annotation requires a two byte fixed length physical value and rejects conflicting logical or converted annotations.
