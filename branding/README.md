# ReactiveDB brand assets

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="ReactiveDB-wordmark-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="ReactiveDB-wordmark-light.svg">
    <img src="ReactiveDB-wordmark.svg" width="360" alt="ReactiveDB — Typed · Async · Reactive">
  </picture>
</p>

Use the square mark for the library and applications. The folded page identifies a `.dbrx` database checkpoint. Keep the journal directory and lock files visually distinct from the checkpoint.

| Use | Application | Database file |
| --- | --- | --- |
| Preview | ![ReactiveDB application](ReactiveDB.png) | ![ReactiveDB database](ReactiveDB-file.png) |
| Scalable artwork | [SVG](ReactiveDB.svg) | [SVG](ReactiveDB-file.svg) |
| NuGet and small previews | [128 px](ReactiveDB.png) | [128 px](ReactiveDB-file.png) |
| Large artwork | [1024 px](ReactiveDB-1024.png) | [1024 px](ReactiveDB-file-1024.png) |
| Windows | [ICO](ReactiveDB.ico) | [ICO](ReactiveDB-file.ico) |
| macOS | [ICNS](ReactiveDB.icns) | [ICNS](ReactiveDB-file.icns) |

[Adaptive logo](ReactiveDB-wordmark.svg) · [Light surfaces](ReactiveDB-wordmark-light.svg) · [Dark surfaces](ReactiveDB-wordmark-dark.svg) · [Workflow infographic](ReactiveDB-overview.svg) · [MIT license](../LICENSE)

## Integration

The repository [build targets](../Directory.Build.targets) embed the application ICO in Windows executables and place the 128 px PNG in NuGet packages. Each ICO contains 16, 24, 32, 48, 64, 128 and 256 px images. ICNS files include 16, 32, 64, 128, 256, 512 and 1024 px images.

Desktop file icons belong to the application that opens a database. Installing the library leaves system associations unchanged. When shipping a desktop application that can open these databases, register the document icon in its installer.

- On Windows, use `ReactiveDB-file.ico` as the default icon for your application's `.dbrx` file type.
- On macOS, include both ICNS files in the app bundle's Resources directory. Use the application icon for the bundle and the document icon for the `dbrx` document type.
- On Linux, use the SVG assets in the desktop icon theme. The [shared MIME declaration](reactivedb.xml) associates `*.dbrx` with the `application-x-reactivedb` icon name. Install the document SVG under that name in the theme's scalable mimetypes directory.

## Visual identity

The three database tiers, pulse and orbit form one mark. Leave the canvas transparent. Use the square icon when the full logo would make the lettering too small to read. Keep the original aspect ratio.

The [adaptive SVG](ReactiveDB-wordmark.svg) uses `prefers-color-scheme` to switch the Reactive lettering from navy `#101C38` to near-white `#FBFCFF`. The tagline and DB gradient change with it. Lettering is drawn as paths so it renders consistently without a local font. The workflow infographic follows the same theme preference.

For Markdown hosts that support `<picture>`, use the markup at the top of this file. Where the application controls the theme independently of the browser, select the light or dark surface SVG explicitly. For a fixed background, use the matching surface variant. Package and desktop icons use the same transparent, text-free application mark in both themes.
