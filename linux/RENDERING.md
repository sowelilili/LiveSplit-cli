# How the Linux version matches the Windows one

LiveSplit's layout code is written against GDI+. The port keeps that code and replaces GDI+ with an emulation on SkiaSharp and OpenGL
(`src/LiveSplit.Platform/Drawing`). What GDI+ does was measured on two screenshots of LiveSplit on Windows. They show someone's own splits, so they
are not in this repository; `test.sh` says how to compare against screenshots of yours.

| | identical | within 1/255 | within 4/255 | mean difference |
| --- | --- | --- | --- | --- |
| a detailed layout with icons and a background image (350x797) | 98.22 % | 99.80 % | 99.87 % | 0.042 |
| default layout (286x519) | 89.50 % | 93.71 % | 95.33 % | 2.53 |

## Why it is not 100 %

- **Default layout:** it uses Segoe UI and Calibri, which come with Windows and may not be redistributed. Selawik and Carlito have the same
  widths, so every glyph is in the right place, but the letters have slightly different shapes. Everything that is not text matches within
  1 or 2 steps. Copying `segoeui.ttf`, `segoeuib.ttf` and `calibrib.ttf` from a Windows machine to `~/.local/share/fonts` should close most of
  the gap; that has not been tried.
- **Detailed layout:** about 1.6 % of the pixels are off by a single step, from how GPUs round linear colours to 8 bit sRGB and from
  GDI+'s fixed-point image scaling. (`LIVESPLIT_SOFTWARE=1` avoids the first part: 99.03 % identical.) About 0.2 % differ visibly when
  enlarged: single samples on the edge of glyphs.

## What GDI+ does

- **Blending** happens in linear light and is rounded to 8 bits after every draw call, because LiveSplit asks for
  `CompositingQuality.GammaCorrected`. The port draws into an sRGB framebuffer, which does exactly that on the GPU.
- **Glyphs** are rasterised at whole pixel sizes even if the layout is scaled, with outline points rounded to 1/64 pixel, 4x4 samples per
  pixel and a 4 bit coverage value that goes through a contrast curve.
- **Glyph origins** snap to quarter pixels: to the nearest one horizontally, to the next one down vertically.
- **TrueType instructions** are executed even with `TextRenderingHint.AntiAlias`. Fonts made with ttfautohint ask whether they run under
  DirectWrite; GDI+ says no, FreeType says yes, so the port changes that question in memory (`FreeTypeOutlines.cs`).
- **Layout:** 1/6 em margin on both sides, 1.03 tracking, 1/8 em added to the height, line heights from the typographic metrics if the
  font says so.
- **Pixel centres** lie on whole coordinates.

Two values are fits without an explanation: text is drawn with a tracking of 1.0305 although 1.03 is documented and used for measuring, and
text that is wider than its rectangle (every `:` in a time) sits 0.12 pixels higher.

## Font versions

The screenshots identify the fonts of the machine they were made on: Google Sans Flex 3.00x (scoring every published release against the
photo leaves 458 wrong samples for 3.000 to 3.007 and 916 for 5.000) and the hinted static files of Fira Code 6.2. Both are bundled so that
the port looks the same regardless of what is installed.
