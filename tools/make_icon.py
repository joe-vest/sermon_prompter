"""Draws the app icon: lines of manuscript, with the reading band forming a cross.

Needs Pillow. Run from the repo root: python tools/make_icon.py
"""

from PIL import Image, ImageDraw

TOP, BOTTOM = (38, 58, 96), (20, 31, 56)
TEXT, CROSS = (128, 146, 180), (247, 190, 72)
SCALE = 8

# Each layout: grid size, stem (x), band (y), cross extent (x, y), text columns (x), text rows (y), corner radius.
# The small ones are drawn in whole pixels so they stay sharp.
LAYOUTS = {
    16: (16, (7, 9), (5, 7), (2, 14), (2, 14), [(3, 6), (10, 13)], [(9, 10), (11, 12)], 0),
    20: (20, (9, 11), (6, 8), (3, 17), (3, 17), [(4, 8), (12, 16)], [(11, 12), (14, 15)], 0),
    24: (24, (11, 13), (7, 9), (3, 21), (3, 21), [(5, 10), (14, 19)], [(13, 14), (16, 17)], 0),
    32: (32, (14, 18), (10, 14), (4, 28), (4, 28), [(6, 12), (20, 26)], [(18, 20), (23, 25)], 0),
}
LARGE = (256, (112, 144), (82, 114), (32, 224), (32, 224), [(48, 96), (160, 208)],
         [(48, 60), (140, 152), (168, 180), (196, 208)], 8)


def draw(size):
    grid, stem, band, across, down, columns, rows, radius = LAYOUTS.get(size, LARGE)
    n = size * SCALE
    k = n / grid

    gradient = Image.new("RGB", (1, n))
    for y in range(n):
        gradient.putpixel((0, y), tuple(round(a + (b - a) * y / n) for a, b in zip(TOP, BOTTOM)))
    image = gradient.resize((n, n))
    pen = ImageDraw.Draw(image)

    def bar(x, y, r, fill):
        pen.rounded_rectangle((x[0] * k, y[0] * k, x[1] * k - 1, y[1] * k - 1), r * k, fill=fill)

    for row in rows:
        for x0, x1 in columns:
            # The last line stops short, like the end of a paragraph.
            if row == rows[-1] and x0 > stem[0]:
                x1 = x0 + (x1 - x0) * 0.6 if radius else x1 - (x1 - x0) // 3
            bar((x0, x1), row, (row[1] - row[0]) / 2 if radius else 0, TEXT)
    bar(stem, down, radius, CROSS)
    bar(across, band, radius, CROSS)

    mask = Image.new("L", (n, n), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, n - 1, n - 1), n * 0.2, fill=255)
    image.putalpha(mask)
    return image.resize((size, size), Image.Resampling.BOX)


if __name__ == "__main__":
    sizes = [256, 128, 64, 48, 40, 32, 24, 20, 16]
    images = [draw(s) for s in sizes]
    images[0].save("src/SermonPrompter.App/icon.ico", sizes=[(s, s) for s in sizes], append_images=images[1:])
    images[1].save("docs/images/icon.png")
