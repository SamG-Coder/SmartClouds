"""Overlay a render on a reference photo and measure how close they are.

    python tools/compare_reference.py OUT.png REFERENCE RENDER [LEFT TOP RIGHT BOTTOM]

Writes one image with three panels: reference | render | the two blended 50/50.
The optional crop (fractions of the reference, default 0 0 1 1) cuts off roofs, trees and so on.

Also prints, for both pictures:
  sky              share of pixels that are clear blue, and their median colour
  cloud            share of pixels that are opaque white or grey cloud
  soft/translucent share of pixels in between. Two different things land here: thin cloud
                   the sky shows through, and shaded cloud that the sky has tinted blue-grey
                   (in the reference photos that is about two thirds of them). Check which
                   by looking at the pictures, not only at this number.
  cloud lum        brightness of the cloud pixels at the 5th..95th percentile (0-255)
  edge sharpness   how abruptly cloud turns into sky (lower = softer)

Render a matching frame with, for example:
    SmartCore --no-lawn --weather broken --eye-height 2 --width 554 --height 1200 --fov 72 --yaw -54 --pitch 66 --paused --advance 2000 --screenshot render.png

Requires Pillow and NumPy.
"""
import sys

import numpy as np
from PIL import Image

PANEL_HEIGHT = 900
GAP = 10


def load_panels(reference_path, render_path, crop):
    reference = Image.open(reference_path).convert("RGB")
    width, height = reference.size
    reference = reference.crop(
        (int(crop[0] * width), int(crop[1] * height), int(crop[2] * width), int(crop[3] * height)))
    render = Image.open(render_path).convert("RGB")

    def fit(image):
        return image.resize((int(image.width * PANEL_HEIGHT / image.height), PANEL_HEIGHT), Image.LANCZOS)

    reference, render = fit(reference), fit(render)
    panel_width = min(reference.width, render.width)

    def centre(image):
        left = (image.width - panel_width) // 2
        return image.crop((left, 0, left + panel_width, PANEL_HEIGHT))

    return centre(reference), centre(render)


def describe(image, name):
    pixels = np.asarray(image).astype(np.float32) / 255.0
    red, green, blue = pixels[..., 0], pixels[..., 1], pixels[..., 2]
    luminance = 0.2126 * red + 0.7152 * green + 0.0722 * blue

    # 0 = saturated blue sky, 1 = neutral white or grey cloud.
    whiteness = np.clip(1.0 - (blue - red) / np.maximum(blue, 1e-3) * 2.2, 0.0, 1.0)
    sky = whiteness < 0.15
    cloud = whiteness > 0.85
    soft = ~sky & ~cloud

    gradient_y, gradient_x = np.gradient(whiteness)
    sharpness = np.sqrt(gradient_x ** 2 + gradient_y ** 2)

    sky_colour = "n/a"
    if sky.sum() > 50:
        sky_colour = "(%3d,%3d,%3d)" % tuple(int(255 * np.median(pixels[sky][:, c])) for c in range(3))

    cloud_luminance = luminance[cloud]
    percentiles = []
    if cloud_luminance.size > 50:
        percentiles = [int(255 * np.percentile(cloud_luminance, p)) for p in (5, 25, 50, 75, 95)]

    print(f"{name:9s} sky {100 * sky.mean():4.1f}% {sky_colour}  cloud {100 * cloud.mean():4.1f}%  "
          f"soft/translucent {100 * soft.mean():4.1f}%  cloud lum p5..p95 {percentiles}  "
          f"edge sharpness {1000 * sharpness[soft].mean() if soft.any() else 0:5.1f}")


def main():
    if len(sys.argv) not in (4, 8):
        sys.exit(__doc__)

    out_path, reference_path, render_path = sys.argv[1:4]
    crop = [float(value) for value in sys.argv[4:8]] if len(sys.argv) == 8 else [0.0, 0.0, 1.0, 1.0]

    reference, render = load_panels(reference_path, render_path, crop)
    panel_width = reference.width

    sheet = Image.new("RGB", (panel_width * 3 + GAP * 2, PANEL_HEIGHT), (0, 0, 0))
    for index, panel in enumerate((reference, render, Image.blend(reference, render, 0.5))):
        sheet.paste(panel, (index * (panel_width + GAP), 0))
    sheet.save(out_path)

    describe(reference, "reference")
    describe(render, "render")


if __name__ == "__main__":
    main()
