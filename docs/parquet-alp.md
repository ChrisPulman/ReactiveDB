# ALP pages

The reader accepts FLOAT and DOUBLE ALP encoding 10, mode 0 with FOR integer encoding 0. Vector sizes follow the page header. Values use the specified two-step decimal multiplication; exception payloads preserve IEEE bits. Invalid dimensions, offsets and duplicate exception positions fail with FormatException.

Wire definition: https://github.com/apache/parquet-format/blob/master/AlpEncoding.md
