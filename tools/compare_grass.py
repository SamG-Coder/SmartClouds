"""Put a lawn render next to a reference photo at the same physical scale and measure both.

    python tools/compare_grass.py OUT.png REFERENCE [RENDER]
           [--crop LEFT TOP RIGHT BOTTOM] [--photo-scale PX_PER_MM] [--render-scale PX_PER_MM]

Writes one image: the photo and the render side by side, both resampled to MEASURE_SCALE pixels
per millimetre of ground, and under each a map of what every pixel was classed as.
--crop (fractions of the photo, default 0 0 1 1) cuts off feet, hoses, paving and so on.
The scales say how many pixels one millimetre of ground covers in each picture; a top-down render
from height h with vertical field of view f covers 2 * h * tan(f / 2) of ground top to bottom.

Prints, for both pictures:
  green / straw / pale / shade
                 share of the pixels in each class, and the average colour of the class.
                 green = living leaf (the whole tuft: colour is judged on a slightly blurred
                 copy, because photos store colour more coarsely than brightness),
                 straw = sunlit dead grass and earth, pale = bleached straw and glare,
                 shade = the dark gaps between and under the blades
  brightness     the 5th..95th percentile of all pixels (0-255)
  contrast at    how much the brightness varies at each size, from single strands (1 mm) to
                 patches of lawn (64 mm): the standard deviation of a band-pass filtered copy
  green at       the same for the green-ness, which shows how big the tufts are

Leave RENDER out to measure the photo alone. Render a matching frame with, for example:
    SmartCore --weather clear --time 12.6 --paused --width 1680 --height 880 --eye-height 1.0 --pitch -90 --fov 24.8 --screenshot render.png
which covers 84 x 44 cm of ground at 2 pixels per millimetre.

Requires Pillow, NumPy and SciPy.
"""
import argparse

import numpy as np
from PIL import Image, ImageOps
from scipy import ndimage

# Both pictures are measured at this many pixels per millimetre of ground.
MEASURE_SCALE = 2.0

# Sizes (mm) of the band-pass filters used for the contrast figures.
BANDS_MM = (1, 2, 4, 8, 16, 32, 64)

# Classification thresholds, on 0-1 sRGB values.
GREEN_EXCESS = 0.045   # (2g - r - b) / (r + g + b) above this is living leaf
SHADE_LUMA = 0.30      # darker than this (and not green) is shade
STRAW_WARMTH = 0.055   # (r - b) / (r + g + b) above this is straw; below it, pale

# Colour is judged on a copy blurred by this much, which mimics the chroma subsampling of photos.
CHROMA_BLUR_MM = 1.0

CLASS_NAMES = ("green", "straw", "pale", "shade")
CLASS_COLOURS = np.array([[70, 160, 50], [205, 175, 120], [245, 240, 225], [40, 35, 35]], dtype=np.uint8)

GAP = 12


def load(path, crop, scale):
    """Returns the cropped picture resampled to MEASURE_SCALE, as float RGB in 0-1."""
    image = ImageOps.exif_transpose(Image.open(path)).convert("RGB")
    width, height = image.size
    image = image.crop(
        (int(crop[0] * width), int(crop[1] * height), int(crop[2] * width), int(crop[3] * height)))
    factor = MEASURE_SCALE / scale
    size = (max(int(round(image.width * factor)), 1), max(int(round(image.height * factor)), 1))
    return np.asarray(image.resize(size, Image.LANCZOS)).astype(np.float32) / 255.0


def luma(pixels):
    return 0.2126 * pixels[..., 0] + 0.7152 * pixels[..., 1] + 0.0722 * pixels[..., 2]


def green_excess(pixels):
    total = np.maximum(pixels.sum(axis=-1), 1e-3)
    return (2.0 * pixels[..., 1] - pixels[..., 0] - pixels[..., 2]) / total


def classify(pixels):
    """Class index per pixel, in the order of CLASS_NAMES."""
    sigma = CHROMA_BLUR_MM * MEASURE_SCALE
    chroma = np.stack([ndimage.gaussian_filter(pixels[..., channel], sigma) for channel in range(3)], axis=-1)
    warmth = (chroma[..., 0] - chroma[..., 2]) / np.maximum(chroma.sum(axis=-1), 1e-3)
    brightness = luma(pixels)

    classes = np.full(brightness.shape, 2, dtype=np.uint8)
    classes[warmth > STRAW_WARMTH] = 1
    classes[brightness < SHADE_LUMA] = 3
    classes[green_excess(chroma) > GREEN_EXCESS] = 0
    return classes


def band_contrast(field):
    """Standard deviation of the field in octave-wide bands centred on BANDS_MM."""
    result = []
    for size in BANDS_MM:
        sigma = size * MEASURE_SCALE * 0.5
        band = ndimage.gaussian_filter(field, sigma * 0.7) - ndimage.gaussian_filter(field, sigma * 1.4)
        result.append(float(band.std()))
    return result


def describe(pixels, name):
    classes = classify(pixels)
    brightness = luma(pixels)

    print(f"{name}  ({pixels.shape[1] / MEASURE_SCALE / 10:.0f} x {pixels.shape[0] / MEASURE_SCALE / 10:.0f} cm)")
    for index, label in enumerate(CLASS_NAMES):
        mask = classes == index
        share = mask.mean() * 100.0
        colour = (pixels[mask].mean(axis=0) * 255.0).round().astype(int) if mask.any() else np.zeros(3, dtype=int)
        print(f"  {label:<6} {share:5.1f}%   rgb {colour[0]:3d} {colour[1]:3d} {colour[2]:3d}")

    mean = (pixels.reshape(-1, 3).mean(axis=0) * 255.0).round().astype(int)
    percentiles = np.percentile(brightness, [5, 25, 50, 75, 95]) * 255.0
    print(f"  mean colour      rgb {mean[0]:3d} {mean[1]:3d} {mean[2]:3d}")
    print("  brightness       " + " | ".join(f"{value:3.0f}" for value in percentiles) + "   (5 | 25 | 50 | 75 | 95 %)")
    sizes = " | ".join(f"{size:4d}" for size in BANDS_MM)
    print(f"  size (mm)        {sizes}")
    print("  contrast at      " + " | ".join(f"{value * 255.0:4.1f}" for value in band_contrast(brightness)))
    print("  green at         " + " | ".join(f"{value * 1000.0:4.1f}" for value in band_contrast(green_excess(pixels))))
    return classes


def to_image(pixels):
    return Image.fromarray((np.clip(pixels, 0.0, 1.0) * 255.0).round().astype(np.uint8))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out")
    parser.add_argument("reference")
    parser.add_argument("render", nargs="?")
    parser.add_argument("--crop", type=float, nargs=4, default=(0.0, 0.0, 1.0, 1.0))
    parser.add_argument("--photo-scale", type=float, default=2.3, help="pixels per millimetre in the photo")
    parser.add_argument("--render-scale", type=float, default=1.0, help="pixels per millimetre in the render")
    args = parser.parse_args()

    panels = [("reference", load(args.reference, args.crop, args.photo_scale))]
    if args.render:
        panels.append(("render", load(args.render, (0.0, 0.0, 1.0, 1.0), args.render_scale)))

    # Compare equal areas of ground: cut both to the size of the smaller one, around the centre.
    height = min(pixels.shape[0] for _, pixels in panels)
    width = min(pixels.shape[1] for _, pixels in panels)

    def centre(pixels):
        top = (pixels.shape[0] - height) // 2
        left = (pixels.shape[1] - width) // 2
        return pixels[top:top + height, left:left + width]

    panels = [(name, centre(pixels)) for name, pixels in panels]

    sheet = Image.new("RGB", (len(panels) * width + (len(panels) - 1) * GAP, 2 * height + GAP), (20, 20, 20))
    for index, (name, pixels) in enumerate(panels):
        classes = describe(pixels, name)
        left = index * (width + GAP)
        sheet.paste(to_image(pixels), (left, 0))
        sheet.paste(Image.fromarray(CLASS_COLOURS[classes]), (left, height + GAP))

    sheet.save(args.out)
    print(f"wrote {args.out}")


if __name__ == "__main__":
    main()
