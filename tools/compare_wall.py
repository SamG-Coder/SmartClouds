"""Put a render of a brick wall next to a reference photo at the same physical scale and measure both.

    python tools/compare_wall.py OUT.png REFERENCE [RENDER]
           [--crop LEFT TOP RIGHT BOTTOM] [--rotate QUARTER_TURNS] [--photo-scale PX_PER_MM]
           [--render-crop LEFT TOP RIGHT BOTTOM] [--render-scale PX_PER_MM]
           [--course MM] [--white R G B] [--match-exposure]

Writes one image: the photo and the render side by side, both resampled to MEASURE_SCALE pixels
per millimetre of wall, and under each the same picture with what was taken for joint marked.
--crop (fractions of the photo, default 0 0 1 1) picks the piece of wall to measure;
--rotate turns the photo first, by quarter turns anticlockwise, until its courses lie level.
The scales say how many pixels one millimetre of wall covers in each picture; a render looking
square at a wall from distance d with vertical field of view f covers 2 * d * tan(f / 2) of wall
top to bottom.

The courses are found by themselves: the picture is cut into upright strips, and in each the
bed joints (the level ones) are the rows that are darker than the wall around them. That copes
with courses that are not quite level or evenly spaced, as in a panorama. --course is roughly
the spacing to expect, in millimetres (brick plus joint; 86).

A photo also has the colour of its light and of the camera's guess at it. If something white is
in the picture, --white gives its colour there (0-255) and the photo is rebalanced so that it
would come out neutral: what is left is the colour of the wall under white light.

A phone picks its own exposure for every photo. --match-exposure does the same for the render:
it is brightened or darkened (in light, not in screen values) until its median brightness is the
photo's, so that what is compared is how the brightness is spread, not how much of it there is.

Prints, for both pictures:
  brick, joint   the average colour of the faces of the bricks and of the middle of the bed joints
                 (0-255), and how bright the joint is next to the brick, in light, per channel
  across joint   the brightness across a bed joint, as a share of the brick's, every 2 mm from
                 8 mm above its middle to 8 mm below: a tooled joint in sun is dark along the
                 edge the sun comes over and light along the other
  brick to brick how much whole bricks differ: the spread of their brightness (as a share), of
                 their redness and of their blueness, and the brightness of the darkest and the
                 lightest twentieth next to the middle one
  within brick   how much the brightness varies on the face of a brick at each size, from the
                 grain (1 mm) to blotches (32 mm): the standard deviation of a band-pass filtered
                 copy, as a share of the brick's brightness
  brightness     the 5th..95th percentile of all pixels (0-255)

Leave RENDER out to measure the photo alone.

Requires Pillow, NumPy and SciPy.
"""
import argparse

import numpy as np
from PIL import Image, ImageOps
from scipy import ndimage

# Both pictures are measured at this many pixels per millimetre of wall.
MEASURE_SCALE = 2.0

# Sizes (mm) of the band-pass filters used for the figures within a brick.
BANDS_MM = (1, 2, 4, 8, 16, 32)

STRIP_MM = 110.0        # width of the upright strips the courses are found in: about half a brick
SEARCH = 0.2            # two bed joints are never nearer to one another than --course less this share of it
JOINT_DIP = 0.06        # a bed joint is at least this much darker than the wall around it (as a share)
JOINT_SMOOTH_MM = 1.5   # ... once the strip has been smoothed by this much
BRICK_FROM_MM = 13.0    # further than this from the middle of a bed joint is brick ...
JOINT_WITHIN_MM = 2.0   # ... and nearer than this is the middle of the joint
PROFILE_MM = 8.0        # the brightness across a joint is printed out to this far from its middle
SAMPLE_MM = (100.0, 50.0)  # width and height of the piece of a brick's face whose colour stands for the brick

MARGIN = 12


def load(path, crop, scale, quarter_turns=0):
    """Returns the cropped picture resampled to MEASURE_SCALE, as float RGB in 0-1."""
    image = ImageOps.exif_transpose(Image.open(path)).convert("RGB")
    if quarter_turns % 4:
        image = image.rotate(90 * quarter_turns, expand=True)
    width, height = image.size
    image = image.crop(
        (int(crop[0] * width), int(crop[1] * height), int(crop[2] * width), int(crop[3] * height)))
    factor = MEASURE_SCALE / scale
    size = (max(int(round(image.width * factor)), 1), max(int(round(image.height * factor)), 1))
    return np.asarray(image.resize(size, Image.LANCZOS)).astype(np.float32) / 255.0


def to_light(pixels):
    return np.where(pixels <= 0.04045, pixels / 12.92, ((pixels + 0.055) / 1.055) ** 2.4)


def to_screen(light):
    light = np.clip(light, 0.0, 1.0)
    return np.where(light <= 0.0031308, light * 12.92, 1.055 * light ** (1.0 / 2.4) - 0.055).astype(np.float32)


def luma(pixels):
    return 0.2126 * pixels[..., 0] + 0.7152 * pixels[..., 1] + 0.0722 * pixels[..., 2]


def rebalance(pixels, white):
    """The picture with its colours scaled, in light, so that 'white' (0-255) comes out neutral and as bright as it was."""
    white_light = to_light(np.asarray(white, np.float32) / 255.0)
    return to_screen(to_light(pixels) * (luma(white_light) / white_light))


def match_exposure(pixels, reference):
    """The picture with its exposure changed so that its median brightness is the reference's."""
    gain = np.median(luma(to_light(reference))) / max(np.median(luma(to_light(pixels))), 1e-4)
    return to_screen(to_light(pixels) * gain)


def find_courses(light, course_mm):
    """Where the bed joints are.

    Returns an array the size of the picture holding, for every pixel, how far it is below the
    middle of the nearest bed joint in millimetres (negative above it), and the spacings found
    between one joint and the next (mm).
    """
    height, width = light.shape
    strip = max(int(round(STRIP_MM * MEASURE_SCALE)), 8)
    expected = course_mm * MEASURE_SCALE
    rows = np.arange(height, dtype=np.float32)
    from_joint = np.zeros((height, width), np.float32)
    spacings = []

    for left in range(0, width, strip):
        right = min(left + strip, width)
        if right - left < strip // 2 and left > 0:
            from_joint[:, left:right] = from_joint[:, left - 1:left]
            continue

        # How much darker each row of the strip is than the wall around it, a little smoothed.
        column = light[:, left:right].mean(axis=1)
        dip = 1.0 - column / ndimage.gaussian_filter1d(column, expected)
        dip = ndimage.gaussian_filter1d(dip, JOINT_SMOOTH_MM * MEASURE_SCALE)

        # The joints: the deepest dips, no two nearer than most of a course. Each is put at the
        # middle of its dip rather than at its darkest row, which in sun is the shadow along one edge.
        joints = []
        order = np.argsort(-dip)
        taken = np.zeros(height, bool)
        reach = int(expected * (1.0 - SEARCH))
        for row in order:
            if dip[row] < JOINT_DIP or taken[row]:
                continue
            first = max(row - int(9 * MEASURE_SCALE), 0)
            within = np.flatnonzero(dip[first:row + int(9 * MEASURE_SCALE) + 1] > max(0.25 * dip[row], JOINT_DIP)) + first
            joints.append(0.5 * float(within[0] + within[-1]))
            taken[max(row - reach, 0):row + reach + 1] = True

        if len(joints) < 2:
            from_joint[:, left:right] = 1e3   # no joints found here: nothing of this strip is measured
            continue

        joints = np.sort(np.array(joints, np.float32))
        spacings.extend(np.diff(joints) / MEASURE_SCALE)
        nearest = joints[np.abs(rows[:, None] - joints[None, :]).argmin(axis=1)]
        away = (rows - nearest) / MEASURE_SCALE
        away[(rows < joints[0] - 0.5 * expected) | (rows > joints[-1] + 0.5 * expected)] = 1e3
        from_joint[:, left:right] = away[:, None]

    return from_joint, np.array(spacings if spacings else [course_mm])


def brick_samples(light_rgb, from_joint, course_mm):
    """The colour of one piece of face from every brick that can be found: an array of RGB rows, in light."""
    height, width = from_joint.shape
    wide = int(round(SAMPLE_MM[0] * MEASURE_SCALE))
    high = int(round(SAMPLE_MM[1] * MEASURE_SCALE))
    middle = 0.5 * course_mm
    samples = []
    for left in range(0, width - wide + 1, int(round(245.0 * MEASURE_SCALE / 2))):   # one sample per half brick along
        # Rows at mid-height of a brick, half a course from a joint: where |from_joint| is greatest.
        column = np.abs(from_joint[:, left + wide // 2])
        column[column > course_mm] = 0.0   # rows of a strip in which no joints were found
        rows = np.flatnonzero((column > middle - 2.0) & (column >= ndimage.maximum_filter1d(column, 9)))
        if len(rows):
            rows = rows[np.insert(np.diff(rows) > high // 2, 0, True)]   # neighbouring rows are the same brick: keep one

        for row in rows:
            top, bottom = row - high // 2, row + high // 2
            if top < 0 or bottom > height:
                continue
            samples.append(light_rgb[top:bottom, left:left + wide].reshape(-1, 3).mean(axis=0))

    return np.array(samples) if samples else np.zeros((0, 3))


def describe(pixels, name, course_mm):
    """Prints the figures for one picture and returns the mask of what was taken for joint."""
    light_rgb = to_light(pixels)
    light = luma(light_rgb)
    from_joint, spacings = find_courses(light, course_mm)
    brick = (np.abs(from_joint) > BRICK_FROM_MM) & (np.abs(from_joint) < course_mm)
    joint = np.abs(from_joint) < JOINT_WITHIN_MM

    brick_colour = light_rgb[brick].mean(axis=0)
    joint_colour = light_rgb[joint].mean(axis=0)
    brick_level = float(np.median(light[brick]))

    def screen(colour):
        return " ".join(f"{v:3.0f}" for v in to_screen(colour) * 255.0)

    print(f"{name}")
    print(f"  courses       {np.median(spacings):.1f} mm apart ({spacings.min():.1f} - {spacings.max():.1f})")
    print(f"  brick         {screen(brick_colour)}      joint {screen(joint_colour)}      joint / brick "
          + " ".join(f"{j / b:.2f}" for j, b in zip(joint_colour, brick_colour)))

    steps = np.arange(-PROFILE_MM, PROFILE_MM + 0.1, 2.0)
    profile = [float(np.median(light[np.abs(from_joint - at) < 0.5])) / brick_level for at in steps]
    print("  across joint  " + " ".join(f"{v:.2f}" for v in profile) + f"   ({steps[0]:+.0f} .. {steps[-1]:+.0f} mm, above to below)")

    samples = brick_samples(light_rgb, from_joint, float(np.median(spacings)))
    if len(samples) >= 8:
        level = luma(samples)
        total = samples.sum(axis=1)
        low, mid, high = np.percentile(level, (5, 50, 95))
        print(f"  brick to brick  brightness +-{np.std(level / mid):.3f}   red +-{np.std(samples[:, 0] / total):.4f}"
              f"   blue +-{np.std(samples[:, 2] / total):.4f}   darkest {low / mid:.2f}  lightest {high / mid:.2f}"
              f"   ({len(samples)} pieces)")

    relative = light / ndimage.gaussian_filter(light, 40.0 * MEASURE_SCALE)
    inside = ndimage.binary_erosion(brick, iterations=int(2 * MEASURE_SCALE))
    bands = []
    for size in BANDS_MM:
        sigma = size * MEASURE_SCALE * 0.5
        band = ndimage.gaussian_filter(relative, sigma * 0.7) - ndimage.gaussian_filter(relative, sigma * 1.4)
        bands.append(float(band[inside].std()))
    print("  within brick  " + " ".join(f"{v * 100:.1f}" for v in bands) + "   (% at " + ", ".join(str(b) for b in BANDS_MM) + " mm)")

    percentiles = np.percentile(luma(pixels) * 255.0, (5, 25, 50, 75, 95))
    print("  brightness    " + " | ".join(f"{v:.0f}" for v in percentiles))
    return joint


def to_image(pixels):
    return Image.fromarray((np.clip(pixels, 0.0, 1.0) * 255.0).round().astype(np.uint8))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out")
    parser.add_argument("reference")
    parser.add_argument("render", nargs="?")
    parser.add_argument("--crop", type=float, nargs=4, default=(0.0, 0.0, 1.0, 1.0))
    parser.add_argument("--rotate", type=int, default=0, help="quarter turns anticlockwise to bring the photo's courses level")
    parser.add_argument("--photo-scale", type=float, default=2.0, help="pixels per millimetre across the photo")
    parser.add_argument("--render-crop", type=float, nargs=4, default=(0.0, 0.0, 1.0, 1.0))
    parser.add_argument("--render-scale", type=float, default=2.0, help="pixels per millimetre in the render")
    parser.add_argument("--course", type=float, default=86.0, help="course spacing to look for (mm)")
    parser.add_argument("--white", type=float, nargs=3, help="colour of something white in the photo (0-255)")
    parser.add_argument("--match-exposure", action="store_true", help="expose the render like the photo")
    args = parser.parse_args()

    reference = load(args.reference, args.crop, args.photo_scale, args.rotate)
    if args.white:
        reference = rebalance(reference, args.white)

    panels = [("reference", reference)]
    if args.render:
        panels.append(("render", load(args.render, args.render_crop, args.render_scale)))

    # Compare equal areas of wall: cut both to the size of the smaller one, around the centre.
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
        joint = describe(pixels, name, args.course)
        left = index * (width + MARGIN)
        sheet.paste(to_image(pixels), (left, 0))
        marked = pixels.copy()
        marked[joint] = (0.1, 0.9, 1.0)
        sheet.paste(to_image(marked), (left, height + MARGIN))

    sheet.save(args.out)
    print(f"wrote {args.out}")


if __name__ == "__main__":
    main()
