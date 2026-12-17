# ISO calendar extraction

DATE_PART, EXTRACT and named functions support week, weekofyear, isoyear, yearweek, dow, dayofweek, weekday, isodow, doy and dayofyear. ISO weeks start on Monday. Week one contains January 4 and may belong to the preceding Gregorian year. YEARWEEK combines the ISO year times 100 and the ISO week.

DOW numbers Sunday as zero. ISODOW numbers Monday as one and Sunday as seven. DOY starts at one on January 1.

DATE_TRUNC accepts week and yearweek for the Monday boundary and isoyear for the first Monday of the ISO year. DOW, ISODOW and DOY aliases truncate to midnight. DATE inputs remain dates. Timestamp kind is preserved. Null inputs return null.
