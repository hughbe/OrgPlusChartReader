# Rasterising

Turning the drawing into pixels.

🟡 **This is the one part not checked against the program.** The harness records the GDI calls the program makes, not the pixels Windows paints for them. The C# rasteriser (`ChartRaster`) follows GDI's documented rules, and those rules are what this page records.

## The rules

**Mapping.** The page is mapped as `MM_ANISOTROPIC` maps it: each coordinate is scaled to the device and rounded, halves away from zero. A pen's width is scaled the same way.

**Fills.** A fill (a box's polygon, a `RoundRect`, an arrowhead, a glyph) paints the pixels whose centres are inside it, counting its top and left edges and not its bottom and right ones. So a rectangle from (*l*, *t*) to (*r*, *b*) paints *l* to *r* − 1 and *t* to *b* − 1. Arrowheads are filled alternately (`SetPolyFillMode` 1), and glyphs by winding.

**Thin pens.** A pen one pixel wide or less is cosmetic: the line is stepped pixel by pixel, without its last pixel, as `LineTo` leaves it.

**Wide pens.** A wider pen is geometric, with round ends and joins, centred on the line. The widened line is filled by the fill rule. So along *y* = 10 a 2-wide pen paints rows 9 and 10, and a 3-wide one rows 8 to 10.

**Clips.** A clip rectangle leaves out its right and bottom edges, so a clip cuts a round end off square.

**Arcs.** An `Arc` runs anticlockwise round the ellipse in its bounds, from the ray through its start point to the ray through its end.

**Bitmaps.** A bitmap stretched over (*l*, *t*) to (*r*, *b*) paints *l* to *r* − 1 and *t* to *b* − 1, as a fill does. Each pixel takes the colour of the source pixel under its centre, as `StretchDIBits` does in the `COLORONCOLOR` stretch mode, which the program sets (`SetStretchBltMode` 3) on the device context before it draws a picture. No pixels are blended.

**Rectangles.** A picture's frame (`Rectangle` with a null brush) paints its outline inside its edges, the pen's width deep.

**Text.** Text is drawn from the TrueType outlines (`glyf`), unhinted and not antialiased, each character at its GDI advance from the last, on the baseline. An underline is at the `post` table's position and thickness.

## Not yet known

🟡 Whether these pixels are Windows's. Nothing has been compared with real GDI output.

That needs the program's calls played through GDI on Windows, to make bitmap goldens: by the Windows Forms explorer, or by a helper that replays the harness's recorded calls. Text will differ most, because Windows hints TrueType glyphs at small sizes and the rasteriser doesn't.

The metafile the harness measures is also drawn differently from the screen: with plain pens instead of geometric ones, for example.

## Evidence

`RasterTests` checks these rules on known pixels, and that every chart in the goldens draws.

The program calls `SetStretchBltMode(dc, 3)` on the device context before each picture's `StretchDIBits`; `test_pictures_are_stretched_colour_on_colour` checks it.
