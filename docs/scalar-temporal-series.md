# Scalar temporal series

RANGE and GENERATE_SERIES accept date or timestamp start and stop values plus an interval. Dates are promoted to midnight timestamps. RANGE excludes the stop; GENERATE_SERIES includes a matching stop. Negative intervals produce descending lists. Null arguments return null. Zero or mixed-sign intervals and incompatible endpoints are rejected. Calendar months clamp the day before elapsed day and microsecond components are applied.
