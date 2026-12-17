# Calendar intervals

INTERVAL stores independent signed months, days and microseconds. CAST and TRY_CAST accept unit pairs such as '1 month 2 days 3 microseconds' and signed hour clocks such as '-25:30:00'. The INTERVAL typed literal uses the same conversion. Canonical text includes every component and can be cast back without losing them.

Comparison and equality normalize each month to thirty days. Stored calendar components remain distinct so later calendar arithmetic can preserve their meaning. Fractional months split into days using thirty days per month, and fractional days split into microseconds.
