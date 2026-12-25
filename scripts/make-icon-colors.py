"""Makes Resources/icons/color: one picture for each Killer icon and size that says what a color does to the black one.

    python scripts/make-icon-colors.py <the icon set's folder> [<icon> ...]

The set's folder holds the finished icons, the black ones in pictures and small and those in the eight colors in colors and
small-colors. The colored ones don't ship. This works out, pixel by pixel, what they have in common, and how close the result comes.
Resources/icons/color/LAYERS.md describes the pictures, and Services/IconColors.cs puts the color on. An icon's black pictures have
to lie in Resources/icons already. Needs numpy and Pillow.
"""
import glob, os, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + '/Resources/icons/'
SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 512)
rgb = lambda text: np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], float)
# The top and the bottom of each gradient, as in Services/FolderColors.cs.
COLORS = {name: (rgb(top), rgb(bottom)) for name, top, bottom in (
    ('red', '#F36661', '#CD403B'), ('orange', '#FEAC42', '#D8861C'), ('yellow', '#FFEF16', '#EAD900'), ('green', '#34BB62', '#0E953C'),
    ('teal', '#35CEBE', '#0FA898'), ('blue', '#5B96EF', '#3570C9'), ('purple', '#CF98F9', '#A972D3'), ('magenta', '#FF68DF', '#EF42B9'))}
PLAIN = [name for name in COLORS if name not in ('red', 'yellow')]           # these two also change the blood or the symbol
BLOOD, DARK_BLOOD, SYMBOL, DARK_SYMBOL = np.array([215., 28, 28]), np.array([92., 0, 8]), 223., 20.
NOTHING, ALL, MIDDLE = 43, 213, 160                                          # how the parts and what was lost are written down
LOW, HIGH = -NOTHING / 170, (255 - NOTHING) / 170


def read(file): return np.asarray(Image.open(file).convert('RGBA')).astype(float)
def solid(picture): return picture[..., :3] * picture[..., 3:] / 255        # each color as much as the pixel is solid
def at_an_end(black): return (solid(black) <= .5) | (solid(black) >= black[..., 3:] - .5)


def paint(black, color, body, blood, symbol, lost, down, always):
    """The icon in a color, from the black one and its layers, as Services/IconColors.cs does it."""
    top, bottom = COLORS[color]
    made = solid(black) + np.where(at_an_end(black), lost[..., None], 0) + body[..., None] * (top * (1 - down) + bottom * down)
    if color == 'red': made += blood[..., None] * (DARK_BLOOD - BLOOD)
    if color == 'yellow' or always: made += symbol[..., None] * (DARK_SYMBOL - SYMBOL)
    alpha = black[..., 3:]
    return np.concatenate([np.where(alpha > 0, made * 255 / np.maximum(alpha, 1), 0).clip(0, 255).round(), alpha], 2)


def off(made, wanted):
    """How far each pixel is from the finished one, as it shows on black or on white, whichever is more."""
    on_black = solid(made) - solid(wanted)
    return np.maximum(abs(on_black), abs(on_black - made[..., 3:] + wanted[..., 3:])).max(2)


def gradient(change, size):
    """The rows where the color begins and ends, from how much of the two each row has."""
    known = np.array([[COLORS[c][0][i], COLORS[c][1][i], *(1. if k == i else 0. for k in range(3))] for c in PLAIN for i in range(3)])
    found = np.linalg.lstsq(known, np.stack([change[c][..., i].sum(1) for c in PLAIN for i in range(3)]), rcond=None)[0]
    much = found[0] + found[1]; down = np.where(much > .6, found[1] / np.maximum(much, 1e-6), 0); inside = (much > .6) & (down > .06) & (down < .94)
    slope, start = np.polyfit(np.arange(size)[inside], down[inside], 1, w=much[inside])
    return np.round(np.clip(slope * np.arange(size) + start, 0, 1) * 255)[:, None, None] / 255


def layers(black, wanted, size, always):
    """body, blood, symbol: how much of each pixel they are. lost: what the black picture's colors ran past their ends."""
    step = lambda part: np.round(np.clip(part, LOW, HIGH) * 170) / 170
    was, alpha, end = solid(black), black[..., 3:], at_an_end(black)
    change = {c: solid(wanted[c]) - was for c in COLORS}; down = gradient(change, size)
    telling, parts = {}, {}                                                   # a color at an end of its own range tells nothing
    square, right = np.zeros((size, size, 4, 4)), np.zeros((size, size, 4))
    for c, (top, bottom) in COLORS.items():
        now = solid(wanted[c]); telling[c] = ((now > .6) & (now < alpha - .6) | (abs(change[c]) < .01)) * 1.
        part = parts[c] = np.zeros((size, size, 3, 4)); part[..., 0] = np.broadcast_to(top * (1 - down) + bottom * down, (size, size, 3)); part[..., 3] = end
        if c == 'red': part[..., 1] = DARK_BLOOD - BLOOD
        if c == 'yellow' or always: part[..., 2] = DARK_SYMBOL - SYMBOL
        square += np.einsum('xyc,xyci,xycj->xyij', telling[c], part, part); right += np.einsum('xyc,xyci,xyc->xyi', telling[c], part, change[c])
    square[..., range(4), range(4)] += np.array([1e-2, 1e-2, 1e-2, 1e-3])
    body, blood, symbol = (step(part) for part in np.moveaxis(np.linalg.solve(square, right[..., None])[..., :3, 0], 2, 0))
    left = sum(((change[c] - np.einsum('xyci,xyi->xyc', parts[c][..., :3], np.dstack([body, blood, symbol]))) * telling[c] * end).sum(2) for c in COLORS)
    count = sum((telling[c] * end).sum(2) for c in COLORS)
    lost = np.clip(np.round(np.where(count > 0, left / np.maximum(count, 1), 0)), -MIDDLE, 255 - MIDDLE)

    # What is all of one thing, or has nothing of another, is written so where that is as good. The flat parts stay flat, and small.
    allowed = .6 if size < 30 else 1.01 if size <= 48 else 2.01; empty, whole = np.zeros((size, size)), np.ones((size, size)); found = [body, blood, symbol, lost]
    worst = lambda these: np.max([off(paint(black, c, *these, down, always), wanted[c]) for c in COLORS], 0)
    for these in ([empty, empty, whole, empty], [empty, whole, empty, empty], [whole, empty, empty, empty], [empty] * 4):
        good = worst(these) <= allowed; found = [np.where(good, new, old) for new, old in zip(these, found)]
    for i, value in ((3, empty), (1, empty), (2, empty), (0, empty), (0, whole)):
        good = worst([value if k == i else each for k, each in enumerate(found)]) <= allowed; found[i] = np.where(good, value, found[i])
    return *found, down


def make(job):
    folder, icon, size = job; end = '' if size == 512 else f'_{size}'
    black = read(f'{HERE}{"" if size == 512 else "small/"}{icon}{end}.png')
    wanted = {c: read(f'{folder}/{"colors" if size == 512 else "small-colors"}/{c}_{icon}{end}.png') for c in COLORS}
    always = icon.startswith('bin_')                                          # its print is dark on every color
    *parts, lost, down = layers(black, wanted, size, always)
    strip = np.zeros((size, 1, 4)); strip[..., :1] = down * 255; strip[..., 1] = 255 if always else 0; strip[..., 3] = 255
    picture = np.concatenate([np.dstack([*(part * 170 + NOTHING for part in parts), lost + MIDDLE]), strip], 1).round().astype('uint8')
    file = f'{HERE}color/{icon}{end}.png'; Image.fromarray(picture, 'RGBA').save(file, optimize=True)
    return size, icon, os.path.getsize(file), np.array([off(paint(black, c, *parts, lost, down, always), wanted[c]) for c in COLORS])


if __name__ == '__main__':
    folder = sys.argv[1]; icons = sys.argv[2:] or sorted(os.path.basename(f)[len('red_'):-len('.png')] for f in glob.glob(folder + '/colors/red_*.png'))
    os.makedirs(HERE + 'color', exist_ok=True)
    with ProcessPoolExecutor(6) as pool:
        for size in SIZES:
            made = list(pool.map(make, [(folder, icon, size) for icon in icons])); every = np.array([each for *_, each in made]); at = np.unravel_index(every.argmax(), every.shape)
            print(f'{size} px: {sum(bytes for _, _, bytes, _ in made) / 1e6:.3f} MB, off by {every.mean():.2f} of 255 on average, {100 * (every > 4.5).mean():.2f}% by more than 4, '
                  f'at most {every.max():.0f} ({list(COLORS)[at[1]]} {icons[at[0]]})', flush=True)
