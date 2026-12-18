# Parquet UNKNOWN logical columns

The flat reader accepts the `UNKNOWN` logical annotation on any supported physical type. The column must contain only undefined values; a defined value, a conflicting converted type, or malformed annotation is rejected. The conversion retains null placeholders supplied by nested column decoders. Other unrecognized logical annotations remain unsupported.
