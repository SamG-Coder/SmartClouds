"""Lay a render of a tree over a photo of a real one and measure both, pixel by pixel.

    python tools/compare_tree.py OUT.png PHOTO OUTLINE.json RENDER.png MARKS.png

PHOTO is a photograph (or a frame of a video) of a tree, taken standing on level ground.
OUTLINE.json describes it, in the photo's own pixel coordinates (x right, y down):

    {
      "base":       [x, y],      foot of the trunk: the middle of it, where it meets the ground
      "horizon":    y,           row of the horizon, i.e. of things at the height of the camera
      "eye_height": 1.5,         height of the camera above the ground in metres
      "trunk":      [[x, y], ...]   outline of the trunk, from the ground to where it divides
    }

Base, horizon and eye height together give the scale: something as far away as the trunk is
eye_height / (base y - horizon) metres per pixel, whatever the lens was. They also say where to put
the camera for the render: at eye height, (base y - horizon) pixels of depression from the trunk.

RENDER and MARKS are two renders from that camera, the second with --mark-trees, which draws wood,
leaves and dead twigs in flat marker colours so that they can be told apart exactly. Any size with
the photo's proportions will do; everything is measured at the render's size.

Writes one image: photo, render, the render's outlines drawn over the photo, and a map of where the
two disagree (white: trunk in both, yellow: in the photo only, magenta: in the render only).

Prints, for the trunk, every quarter of a metre up from the ground: how far its middle has moved
sideways from the foot and how wide it is, in both pictures, and at the end how far apart the two
outlines are on average.

Requires Pillow and NumPy.
"""
import argparse
import json

import numpy as np
from PIL import Image, ImageDraw, ImageOps

GAP = 12
STEP_M = 0.25                       # the table has a row every so many metres of height
PHOTO_ONLY = (255, 220, 0)
RENDER_ONLY = (255, 0, 255)
BOTH = (255, 255, 255)


def load_outline(path, size):
    """Reads the outline file and brings its coordinates to an image of the given size."""
    with open(path, encoding="utf-8") as file:
        outline = json.load(file)
    photo_width, photo_height = outline["size"]
    sx, sy = size[0] / photo_width, size[1] / photo_height
    return {
        "base": (outline["base"][0] * sx, outline["base"][1] * sy),
        "horizon": outline["horizon"] * sy,
        "eye_height": outline.get("eye_height", 1.5),
        "trunk": [(x * sx, y * sy) for x, y in outline["trunk"]],
    }


def polygon_mask(points, size):
    mask = Image.new("L", size, 0)
    ImageDraw.Draw(mask).polygon(points, fill=255)
    return np.asarray(mask) > 127


def wood_mask(marks):
    """Pixels of a --mark-trees render that are at least half wood (magenta)."""
    r, g, b = (marks[..., i].astype(np.float32) for i in range(3))
    return (np.minimum(r, b) - g) > 110


def rows_of(mask, near_x):
    """For every row: left edge, right edge of the run of set pixels nearest to near_x[row], or NaN."""
    height, width = mask.shape
    left = np.full(height, np.nan)
    right = np.full(height, np.nan)
    for y in range(height):
        xs = np.flatnonzero(mask[y])
        if xs.size == 0 or np.isnan(near_x[y]):
            continue
        breaks = np.flatnonzero(np.diff(xs) > 2)
        starts = np.concatenate(([0], breaks + 1))
        ends = np.concatenate((breaks, [xs.size - 1]))
        middles = (xs[starts] + xs[ends]) / 2.0
        # A run only counts if it is a fair share of the widest one: twigs are not the trunk.
        widths = xs[ends] - xs[starts] + 1
        distance = np.where(widths >= 0.4 * widths.max(), np.abs(middles - near_x[y]), np.inf)
        run = int(np.argmin(distance))
        left[y], right[y] = xs[starts[run]], xs[ends[run]] + 1
    return left, right


def trunk_report(outline, photo_trunk, render_wood):
    """Prints the table and returns (rows compared, shift applied to the render in pixels)."""
    height = photo_trunk.shape[0]
    base_x, base_y = outline["base"]
    metres_per_pixel = outline["eye_height"] / (base_y - outline["horizon"])

    rows = np.flatnonzero(photo_trunk.any(axis=1))
    top, bottom = rows.min(), min(rows.max(), height - 1)

    photo_middle = np.full(height, np.nan)
    photo_middle[top:bottom + 1] = base_x
    photo_left, photo_right = rows_of(photo_trunk, photo_middle)
    photo_middle = (photo_left + photo_right) / 2.0

    # The render's trunk is looked for where the photo's is, row by row from the ground up.
    render_left, render_right = rows_of(render_wood, photo_middle)

    # The foot of the render's trunk is brought onto the photo's: lean and width are what is being
    # compared, not how well the camera was aimed.
    foot = slice(bottom - max(int(0.15 / metres_per_pixel), 2), bottom + 1)
    foot_shift = np.nanmean((photo_left + photo_right)[foot] / 2.0) - np.nanmean((render_left + render_right)[foot] / 2.0)
    foot_shift = 0.0 if np.isnan(foot_shift) else foot_shift

    wood_rows = np.flatnonzero(render_wood[:, int(max(min(base_x - foot_shift, render_wood.shape[1] - 1), 0))])
    render_base_y = wood_rows.max() if wood_rows.size else np.nan

    cm = metres_per_pixel * 100.0
    print(f"scale at the trunk: {cm * 10:.1f} mm per pixel; photo's trunk traced from the ground to {(bottom - top) * metres_per_pixel:.2f} m")
    print(f"render's foot is {foot_shift:+.1f} px sideways and {render_base_y - bottom:+.0f} px below the photo's (sideways shift removed below)")
    print()
    print("  height     middle, cm from foot      width, cm")
    print("    m        photo   render   diff     photo   render   diff")

    rows_compared = []
    step = STEP_M / metres_per_pixel
    y = float(bottom)
    while y >= top:
        r = int(round(y))
        pm = ((photo_left[r] + photo_right[r]) / 2.0 - base_x) * cm
        pw = (photo_right[r] - photo_left[r]) * cm
        rm = ((render_left[r] + render_right[r]) / 2.0 + foot_shift - base_x) * cm
        rw = (render_right[r] - render_left[r]) * cm
        print(f"  {(bottom - r) * metres_per_pixel:5.2f}    {pm:7.1f} {rm:8.1f} {rm - pm:6.1f}   {pw:7.1f} {rw:8.1f} {rw - pw:6.1f}")
        y -= step

    valid = ~np.isnan(photo_left) & ~np.isnan(render_left)
    middle_error = np.abs((render_left + render_right) / 2.0 + foot_shift - (photo_left + photo_right) / 2.0)[valid]
    width_error = np.abs((render_right - render_left) - (photo_right - photo_left))[valid]
    edge_error = np.concatenate((
        np.abs(render_left + foot_shift - photo_left)[valid], np.abs(render_right + foot_shift - photo_right)[valid]))

    shifted = np.roll(render_wood, int(round(foot_shift)), axis=1)
    band = np.zeros_like(photo_trunk)
    band[top:bottom + 1] = True
    span = np.zeros_like(photo_trunk)
    lo = int(np.nanmin(photo_left)) - int(0.3 / metres_per_pixel)
    hi = int(np.nanmax(photo_right)) + int(0.3 / metres_per_pixel)
    span[:, max(lo, 0):hi] = True
    both = (photo_trunk & shifted & band).sum()
    either = ((photo_trunk | (shifted & span)) & band).sum()

    print()
    print(f"rows compared: {valid.sum()} of {bottom - top + 1}")
    print(f"middle of the trunk off by  {middle_error.mean() * cm:5.1f} cm on average, {middle_error.max() * cm:5.1f} cm at worst")
    print(f"width off by                {width_error.mean() * cm:5.1f} cm on average, {width_error.max() * cm:5.1f} cm at worst")
    print(f"outline off by              {edge_error.mean() * cm:5.1f} cm on average ({edge_error.mean():.1f} px)")
    print(f"overlap of the two trunks   {100.0 * both / max(either, 1):5.1f} %  (within 30 cm of the photo's trunk)")
    return (top, bottom), foot_shift


def outline_of(mask):
    """The pixels of a mask that touch a pixel outside it."""
    inside = mask.copy()
    inside[1:] &= mask[:-1]
    inside[:-1] &= mask[1:]
    inside[:, 1:] &= mask[:, :-1]
    inside[:, :-1] &= mask[:, 1:]
    return mask & ~inside


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out")
    parser.add_argument("photo")
    parser.add_argument("outline")
    parser.add_argument("render")
    parser.add_argument("marks")
    args = parser.parse_args()

    render = Image.open(args.render).convert("RGB")
    marks = Image.open(args.marks).convert("RGB")
    size = render.size
    photo = ImageOps.exif_transpose(Image.open(args.photo)).convert("RGB").resize(size, Image.LANCZOS)
    outline = load_outline(args.outline, size)

    photo_trunk = polygon_mask(outline["trunk"], size)
    render_wood = wood_mask(np.asarray(marks))
    (top, bottom), shift = trunk_report(outline, photo_trunk, render_wood)
    shifted = np.roll(render_wood, int(round(shift)), axis=1)

    # Outlines over the photo.
    over = np.asarray(photo).copy()
    over[outline_of(shifted)] = RENDER_ONLY
    over[outline_of(photo_trunk)] = PHOTO_ONLY

    # Where the two disagree.
    difference = (np.asarray(photo) * 0.35).astype(np.uint8)
    difference[photo_trunk & ~shifted] = PHOTO_ONLY
    difference[shifted & ~photo_trunk] = RENDER_ONLY
    difference[photo_trunk & shifted] = BOTH

    panels = [photo, render, Image.fromarray(over), Image.fromarray(difference)]
    sheet = Image.new("RGB", (size[0] * len(panels) + GAP * (len(panels) - 1), size[1]), (20, 20, 20))
    for i, panel in enumerate(panels):
        sheet.paste(panel, (i * (size[0] + GAP), 0))
    sheet.save(args.out)
    print(f"\nwrote {args.out}: photo | render | outlines over the photo (yellow photo, magenta render) | disagreement")


if __name__ == "__main__":
    main()
