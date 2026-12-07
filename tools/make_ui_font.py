"""Bakes the font of the user interface into src/SmartEngine/Ui/ui_font.bin.

    python tools/make_ui_font.py [OUT.bin] [--preview PREVIEW.png]

The font is Aileron Regular (by Sora Sagano; dedicated to the public domain, CC0 1.0), which
Pillow carries as its default scalable font. Every glyph is stored as a distance field: each
texel holds how far it is from the glyph's outline (0.5 on the outline, more inside, less
outside), which lets one small picture serve text of any size with sharp edges.

The file: "SUIF", then little-endian
    u16 atlas width, u16 atlas height,
    f32 em size (px), f32 ascent, f32 descent, f32 line height, f32 spread (px),
    u32 number of glyphs,
    per glyph: u32 code point, f32 advance,
               f32 x, f32 y   - the glyph's picture, from the pen and from the top of the line (px),
               f32 width, f32 height - of that picture (px),
               u16 atlas x, u16 atlas y - where it is in the atlas,
    then the atlas, one byte a texel, row by row.

Requires Pillow (with FreeType), NumPy and SciPy.
"""
import argparse
import struct

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

EM = 40            # size the glyphs are stored at (px)
SPREAD = 5         # the field runs this far either side of the outline (px)
SUPERSAMPLE = 4    # glyphs are drawn this many times larger to find the outline finely
ATLAS = 512
CHARACTERS = [chr(c) for c in range(32, 127)] + list("×°²·–—•…")


def distance_field(font_big, character):
    """The glyph's field at EM size, with SPREAD px of margin, and where its picture sits (left, top)."""
    left, top, right, bottom = font_big.getbbox(character)
    pad = SPREAD * SUPERSAMPLE
    width = max(right - left, 1) + 2 * pad
    height = max(bottom - top, 1) + 2 * pad
    # Whole texels at EM size.
    width += -width % SUPERSAMPLE
    height += -height % SUPERSAMPLE

    picture = Image.new("L", (width, height), 0)
    ImageDraw.Draw(picture).text((pad - left, pad - top), character, font=font_big, fill=255)
    inside = np.asarray(picture) > 127
    signed = ndimage.distance_transform_edt(~inside) - ndimage.distance_transform_edt(inside)   # > 0 outside
    field = np.clip(0.5 - signed / (2.0 * pad), 0.0, 1.0)
    field = field.reshape(height // SUPERSAMPLE, SUPERSAMPLE, width // SUPERSAMPLE, SUPERSAMPLE).mean(axis=(1, 3))
    return field, (left - pad) / SUPERSAMPLE, (top - pad) / SUPERSAMPLE


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out", nargs="?", default="src/SmartEngine/Ui/ui_font.bin")
    parser.add_argument("--preview", help="also save the atlas as a picture")
    args = parser.parse_args()

    font = ImageFont.load_default(EM)
    font_big = ImageFont.load_default(EM * SUPERSAMPLE)
    if "Aileron" not in font.getname()[0]:
        raise SystemExit(f"Expected Pillow's default font to be Aileron, found {font.getname()}.")

    ascent, descent = font.getmetrics()
    atlas = np.zeros((ATLAS, ATLAS), np.float32)
    glyphs = []
    x = y = shelf = 0
    for character in CHARACTERS:
        field, left, top = distance_field(font_big, character)
        height, width = field.shape
        if x + width > ATLAS:
            x, y, shelf = 0, y + shelf, 0
        if y + height > ATLAS:
            raise SystemExit("The atlas is too small for the glyphs.")

        atlas[y:y + height, x:x + width] = field
        glyphs.append((ord(character), font.getlength(character), left, top, width, height, x, y))
        x += width
        shelf = max(shelf, height)

    with open(args.out, "wb") as out:
        out.write(b"SUIF")
        out.write(struct.pack("<HHfffffI", ATLAS, ATLAS, EM, ascent, descent, ascent + descent, SPREAD, len(glyphs)))
        for glyph in glyphs:
            out.write(struct.pack("<IfffffHH", *glyph))
        out.write((atlas * 255.0).round().astype(np.uint8).tobytes())

    if args.preview:
        Image.fromarray((atlas * 255.0).round().astype(np.uint8)).save(args.preview)

    print(f"wrote {args.out}: {len(glyphs)} glyphs, used {y + shelf} of {ATLAS} rows, ascent {ascent}, descent {descent}")


if __name__ == "__main__":
    main()
