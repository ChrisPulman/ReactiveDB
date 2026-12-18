# Canonical Unicode normalization

UnicodeCanonical implements Unicode 17 NFC/NFD in managed C#, including recursive canonical decomposition, stable combining-class ordering, composition exclusions and algorithmic Hangul. It rejects malformed UTF-16 and null input. Ordering takes O(n log n) for a combining sequence. No globalization data or network access is required at runtime.

Data: https://www.unicode.org/Public/17.0.0/ucd/UnicodeData.txt and DerivedNormalizationProps.txt. Algorithm: https://www.unicode.org/reports/tr15/tr15-57.html. Unicode data license is in unicode-canonical/LICENSE.txt. Generate.cs reproduces tables with dotnet run --file Generate.cs -- UCD_DIRECTORY OUTPUT_FILE.

71FD6A206A2C0CDD41FEB6B7F656AA31091DB45E9CEDC926985D718397F9E488  DerivedNormalizationProps.txt
E7A93B009565CFCE55919A381437AC4DB883E9DA2126FA28B91D12732BC53D96  LICENSE.txt
5019FFD530751A741900C849C0E010332F142A3612234639BD200B82138A87DB  NormalizationTest.txt
2E1EFC1DCB59C575EEDF5CCAE60F95229F706EE6D031835247D843C11D96470C  UnicodeData.txt

Generate.cs updates the packed constants in the existing UnicodeCanonicalData.cs template; the surrounding decoder remains reviewable C#. Verify.cs is an optional standalone corpus runner: compile it with UnicodeCanonical.cs and UnicodeCanonicalData.cs, then pass the official NormalizationTest.txt path. Run it for net10.0 and net11.0 with DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1. The full Unicode 17 corpus contains 20,034 rows and performs 200,340 NFC/NFD comparisons.
