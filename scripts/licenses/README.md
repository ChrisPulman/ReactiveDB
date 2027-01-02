# Desktop notice licence sources

These plain text files are inputs to offline desktop packaging. Package-specific copyright and project details come from the restored NuGet packages. The standard licence texts retain their upstream wording.

- `MIT.txt`, `Apache-2.0.txt` and `PostgreSQL.txt` come from the [SPDX licence list data, version 3.27.0](https://github.com/spdx/license-list-data/tree/v3.27.0/text).
- `Inter.txt` contains the full [Inter 3.19 licence](https://github.com/rsms/inter/blob/v3.19/LICENSE.txt). Its leading attribution also records the copyright and version stored in the name table of `Inter-Regular.ttf` in [the source commit recorded by Avalonia.Fonts.Inter 12.2.2](https://github.com/AvaloniaUI/Avalonia/blob/544998eebf83ef4682b3201b40118a5554f9a69d/src/Avalonia.Fonts.Inter/Assets/Inter-Regular.ttf). That font reports version `3.019;git-0a5106e0b` and `Copyright 2020 The Inter Project Authors (https://github.com/rsms/inter)`.

The Inter font has its own SIL Open Font License 1.1. The Avalonia.Fonts.Inter package's MIT expression covers its Avalonia integration code. When updating that dependency, check the embedded font's attribution and licence again.

ANGLE, SkiaSharp, HarfBuzzSharp and the .NET runtime notices are read from the actual restored packages. Their upstream notices are not replaced by these standard texts.
