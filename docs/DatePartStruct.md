# Extract several date fields

DATE_PART and DATEPART accept a constant list of unique field names and one temporal value. The result is a STRUCT with fields in the requested order.

SELECT p.* FROM (SELECT date_part(['year','month'], DATE '2024-03-02') AS p) t

The result contains 2024 and 3. The same scalar field evaluators define aliases, units and numeric results. Null input produces null field values. Duplicate names, empty lists and unsupported units are rejected during binding.
