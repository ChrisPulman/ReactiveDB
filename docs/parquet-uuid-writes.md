# Parquet UUID writes

Use typeof(Guid) in the column schema. Values are optional and nulls retain definition levels. The writer emits UUID logical metadata over FIXED_LEN_BYTE_ARRAY with width 16, using network byte order. For example, 00112233-4455-6677-8899-aabbccddeeff has payload 00112233445566778899AABBCCDDEEFF. All existing compression and checksum options apply.

Format reference: https://parquet.apache.org/docs/file-format/types/logicaltypes/#uuid
