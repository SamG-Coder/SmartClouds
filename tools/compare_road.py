"""Put a render of a road surface next to a reference photo at the same physical scale and measure both.

    python tools/compare_road.py OUT.png REFERENCE [RENDER]
           [--crop LEFT TOP RIGHT BOTTOM] [--photo-scale PX_PER_MM] [--photo-squash FRACTION]
           [--render-scale PX_PER_MM] [--match-exposure]

Writes one image: the photo and the render side by side, both resampled to MEASURE_SCALE pixels
per millimetre of road, and under each a map of what every pixel was classed as.
--crop (fractions of the photo, default 0 0 1 1) picks the piece of road to measure and cuts off
shoes, kerbs and whatever else is in the picture.
The scales say how many pixels one millimetre of road covers in each picture; a top-down render
from height h with vertical field of view f covers 2 * h * tan(f / 2) of road top to bottom.
A photo taken looking ahead rather than straight down shows the road squashed along the line of
sight: --photo-squash is the cosine of the angle between the line of sight and straight down
(1 = looking straight down), and the crop is stretched back by it.

A phone picks its own exposure for every photo. --match-exposure does the same for the render:
it is brightened or darkened (in light, not in screen values) until its median brightness is the
photo's, so that what is compared is how the brightness is spread, not how much of it there is.

Prints, for both pictures:
  paint / pale / mid / dark / tar
                 share of the pixels in each class, and the average colour of the class.
                 paint = line marking (light over much more than a chip's width),
                 tar = bitumen that has come up and covers the chips (darker than the road at
                 large, in patches too wide to be one chip), and of the rest: pale = pale grit
                 and glints, much lighter than the road around them, dark = dark chips and
                 the shade between chips, clearly darker than the road around them, mid = the
                 rest
  brightness     the 5th..95th percentile of all pixels (0-255)
  contrast at    how much the brightness varies at each size, from a grain of sand (1 mm)
                 through the chips themselves (4-16 mm) to stains and patches (64 mm): the
                 standard deviation of a band-pass filtered copy. At MEASURE_SCALE the 1 mm
                 figure sits at the limit of what the pixels can hold: read it as rough
  tar spots      how many patches of tar there are per square metre and how big the typical one is

Leave RENDER out to measure the photo alone.

Requires Pillow, NumPy and SciPy.
"""
import argparse

import numpy as np
from PIL import Image, ImageOps
from scipy import ndimage

# Both pictures are measured at this many pixels per millimetre of road.
MEASURE_SCALE = 2.0

# Sizes (mm) of the band-pass filters used for the contrast figures.
BANDS_MM = (1, 2, 4, 8, 16, 32, 64)

# Classification thresholds, on 0-1 sRGB values.
PAINT_MM = 15.0        # paint is judged on a copy blurred by this much: wider than any chip
PAINT_LUMA = 0.70      # lighter than this over that width is paint
TAR = 0.78             # darker than the road at large by this factor ...
TAR_MM = 7.0           # ... over a patch that a disc this wide fits into, is tar: wider than the dark between chips
AT_LARGE_MM = 40.0     # "the road at large" is the average over this much
SURROUND_MM = 10.0     # "the road around a pixel" is the average over this much
PALE = 1.45            # brighter than the road around it by this factor is pale grit or a glint
DARK = 0.80            # darker than the road around it by this factor is a dark chip or shade

CLASS_NAMES = ("paint", "pale", "mid", "dark", "tar")
CLASS_COLOURS = np.array(
    [[250, 250, 240], [255, 200, 60], [150, 150, 160], [70, 70, 90], [10, 10, 10]], dtype=np.uint8)

MARGIN = 12


def load(path, crop, scale, squash):
    """Returns the cropped picture resampled to MEASURE_SCALE, as float RGB in 0-1."""
    image = ImageOps.exif_transpose(Image.open(path)).convert("RGB")
    width, height = image.size
    image = image.crop(
        (int(crop[0] * width), int(crop[1] * height), int(crop[2] * width), int(crop[3] * height)))
    factor = MEASURE_SCALE / scale
    size = (max(int(round(image.width * factor)), 1), max(int(round(image.height * factor / squash)), 1))
    return np.asarray(image.resize(size, Image.LANCZOS)).astype(np.float32) / 255.0


def to_light(pixels):
    return np.where(pixels <= 0.04045, pixels / 12.92, ((pixels + 0.055) / 1.055) ** 2.4)


def to_screen(light):
    light = np.clip(light, 0.0, 1.0)
    return np.where(light <= 0.0031308, light * 12.92, 1.055 * light ** (1.0 / 2.4) - 0.055).astype(np.float32)


def match_exposure(pixels, reference):
    """The picture with its exposure changed so that its median brightness is the reference's."""
    gain = np.median(luma(to_light(reference))) / max(np.median(luma(to_light(pixels))), 1e-4)
    return to_screen(to_light(pixels) * gain)


def luma(pixels):
    return 0.2126 * pixels[..., 0] + 0.7152 * pixels[..., 1] + 0.0722 * pixels[..., 2]


def disc(radius_mm):
    """A round structuring element of that radius."""
    radius = max(int(round(radius_mm * MEASURE_SCALE)), 1)
    y, x = np.ogrid[-radius:radius + 1, -radius:radius + 1]
    return x * x + y * y <= radius * radius


def classify(pixels):
    """Class index per pixel, in the order of CLASS_NAMES."""
    brightness = luma(pixels)

    def blurred(field, millimetres):
        return ndimage.gaussian_filter(field, millimetres * MEASURE_SCALE * 0.5)

    def around(millimetres, without):
        """Average brightness over that much road, leaving out the pixels in a mask."""
        kept = (~without).astype(np.float32)
        return blurred(brightness * kept, millimetres) / np.maximum(blurred(kept, millimetres), 1e-3)

    paint = blurred(brightness, PAINT_MM) > PAINT_LUMA

    # Tar and single dark chips are both dark; what tells them apart is size. A dark
    # patch counts as tar, all of it, if somewhere a disc TAR_MM wide fits into it.
    dark = ~paint & (blurred(brightness, 1.5) < TAR * around(AT_LARGE_MM, without=paint))
    dark = ndimage.binary_closing(dark, disc(1.0))
    tar = ndimage.binary_propagation(ndimage.binary_opening(dark, disc(TAR_MM * 0.5)), mask=dark)

    # What the road around a pixel is like is judged without the paint and the tar in it.
    surround = around(SURROUND_MM, without=paint | tar)

    classes = np.full(brightness.shape, 2, dtype=np.uint8)
    classes[brightness > surround * PALE] = 1
    classes[brightness < surround * DARK] = 3
    classes[paint] = 0
    classes[tar] = 4
    return classes


def band_contrast(field):
    """Standard deviation of the field in octave-wide bands centred on BANDS_MM."""
    result = []
    for size in BANDS_MM:
        sigma = size * MEASURE_SCALE * 0.5
        band = ndimage.gaussian_filter(field, sigma * 0.7) - ndimage.gaussian_filter(field, sigma * 1.4)
        result.append(float(band.std()))
    return result


def tar_spots(classes):
    """(patches of tar per square metre, median size of a patch in mm), ignoring specks under 5 mm across."""
    labels, count = ndimage.label(classes == 4)
    if count == 0:
        return 0.0, 0.0
    areas = ndimage.sum_labels(np.ones_like(labels), labels, np.arange(1, count + 1)) / (MEASURE_SCALE * MEASURE_SCALE)
    sizes = 2.0 * np.sqrt(areas / np.pi)              # diameter of the disc of the same area, mm
    sizes = sizes[sizes >= 5.0]
    square_metres = classes.size / (MEASURE_SCALE * MEASURE_SCALE) / 1e6
    return sizes.size / square_metres, float(np.median(sizes)) if sizes.size else 0.0


def describe(pixels, name):
    classes = classify(pixels)
    brightness = luma(pixels)

    print(f"{name}  ({pixels.shape[1] / MEASURE_SCALE / 10:.0f} x {pixels.shape[0] / MEASURE_SCALE / 10:.0f} cm)")
    for index, label in enumerate(CLASS_NAMES):
        mask = classes == index
        share = mask.mean() * 100.0
        colour = (pixels[mask].mean(axis=0) * 255.0).round().astype(int) if mask.any() else np.zeros(3, dtype=int)
        print(f"  {label:<7} {share:5.1f}%   rgb {colour[0]:3d} {colour[1]:3d} {colour[2]:3d}")

    mean = (pixels.reshape(-1, 3).mean(axis=0) * 255.0).round().astype(int)
    percentiles = np.percentile(brightness, [5, 25, 50, 75, 95]) * 255.0
    per_square_metre, typical = tar_spots(classes)
    print(f"  mean colour      rgb {mean[0]:3d} {mean[1]:3d} {mean[2]:3d}")
    print("  brightness       " + " | ".join(f"{value:3.0f}" for value in percentiles) + "   (5 | 25 | 50 | 75 | 95 %)")
    sizes = " | ".join(f"{size:4d}" for size in BANDS_MM)
    print(f"  size (mm)        {sizes}")
    print("  contrast at      " + " | ".join(f"{value * 255.0:4.1f}" for value in band_contrast(brightness)))
    print(f"  tar spots        {per_square_metre:.0f} per square metre, typically {typical:.0f} mm across")
    return classes


def to_image(pixels):
    return Image.fromarray((np.clip(pixels, 0.0, 1.0) * 255.0).round().astype(np.uint8))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out")
    parser.add_argument("reference")
    parser.add_argument("render", nargs="?")
    parser.add_argument("--crop", type=float, nargs=4, default=(0.0, 0.0, 1.0, 1.0))
    parser.add_argument("--photo-scale", type=float, default=2.0, help="pixels per millimetre across the photo")
    parser.add_argument("--photo-squash", type=float, default=1.0, help="how much the photo is squashed along the line of sight (1 = not)")
    parser.add_argument("--render-scale", type=float, default=2.0, help="pixels per millimetre in the render")
    parser.add_argument("--match-exposure", action="store_true", help="expose the render like the photo")
    args = parser.parse_args()

    panels = [("reference", load(args.reference, args.crop, args.photo_scale, args.photo_squash))]
    if args.render:
        panels.append(("render", load(args.render, (0.0, 0.0, 1.0, 1.0), args.render_scale, 1.0)))

    # Compare equal areas of road: cut both to the size of the smaller one, around the centre.
    height = min(pixels.shape[0] for _, pixels in panels)
    width = min(pixels.shape[1] for _, pixels in panels)

    def centre(pixels):
        top = (pixels.shape[0] - height) // 2
        left = (pixels.shape[1] - width) // 2
        return pixels[top:top + height, left:left + width]

    panels = [(name, centre(pixels)) for name, pixels in panels]
    if args.match_exposure and len(panels) == 2:
        panels[1] = ("render", match_exposure(panels[1][1], panels[0][1]))

    sheet = Image.new("RGB", (len(panels) * width + (len(panels) - 1) * MARGIN, 2 * height + MARGIN), (20, 20, 20))
    for index, (name, pixels) in enumerate(panels):
        classes = describe(pixels, name)
        left = index * (width + MARGIN)
        sheet.paste(to_image(pixels), (left, 0))
        sheet.paste(Image.fromarray(CLASS_COLOURS[classes]), (left, height + MARGIN))

    sheet.save(args.out)
    print(f"wrote {args.out}")


if __name__ == "__main__":
    main()
