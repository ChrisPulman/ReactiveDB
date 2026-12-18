# Offset clock SQL

TIMETZ and TIME WITH TIME ZONE support typed literals and CAST. Values retain local microseconds and explicit UTC offsets independently of the host time zone. Invalid casts fail; TRY_CAST returns NULL.

TIMETZ_BYTE_COMPARABLE returns an unsigned 64-bit ordering key. SQL comparisons use the same clock ordering. TYPEOF reports TIME WITH TIME ZONE.
