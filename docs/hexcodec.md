# Hexadecimal conversions

HEX and TO_HEX format integers in uppercase base 16 and text as UTF-8 bytes. Binary inputs retain every byte. UNHEX and FROM_HEX return blobs; an odd leading digit is padded with zero. Invalid digits and unsupported operands throw FormatException. NULL propagates.
