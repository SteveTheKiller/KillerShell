"""Makes the colored folder icons (Resources/icons/<color>_<icon>.png) from the black ones.

    python scripts/make-folder-colors.py <output folder>

The masters in brand/icons say how much of each pixel is black fill, drip or symbol. The shipped black icon is then
recolored in those places only, so its outline and shadow stay exactly as they are. Needs Pillow and numpy.
Services/FolderColors.cs lists the same colors for the picker.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICONS = ['folder_icon', 'home_folder_icon', 'desktop_folder_icon', 'documents_folder_icon', 'downloads_folder_icon',
         'pictures_folder_icon', 'music_folder_icon', 'videos_folder_icon', 'favorites_folder_icon',
         'program_files_icon', 'windows_folder_icon', 'recents_icon', 'search_results_icon']
# The top and bottom of each fill, the step a selection's gradient has.
COLORS = {
    'red': ('#F36661', '#CD403B'), 'orange': ('#FEAC42', '#D8861C'), 'yellow': ('#FFEF16', '#EAD900'),
    'green': ('#34BB62', '#0E953C'), 'teal': ('#35CEBE', '#0FA898'), 'blue': ('#5B96EF', '#3570C9'),
    'purple': ('#CF98F9', '#A972D3'), 'magenta': ('#FF68DF', '#EF42B9'),
}
DRIP, SYMBOL = (218, 28, 28), 223
DARK_DRIP = {'red': (92, 0, 8)}      # red drips don't show on red
DARK_SYMBOL = {'yellow': 20}         # nor light symbols on yellow
TOP, BOTTOM = 23, 133                # where the fill starts and ends at 160 pixels
SIDE, LEFT, UP = 921, -32.25, -32    # the crop the black icons were shrunk from


def shrink(plane):
    page = np.zeros((1400, 1400), np.float32)
    page[252:1148, 252:1148] = plane
    box = (LEFT + 252, UP + 252, LEFT + 252 + SIDE, UP + 252 + SIDE)
    return np.asarray(Image.fromarray(page).resize((160, 160), Image.LANCZOS, box=box), float)


def load(*path):
    return np.asarray(Image.open(os.path.join(ROOT, *path)).convert('RGBA')).astype(float)


def widest(plane):
    return np.asarray(Image.fromarray(plane.astype(np.uint8)).filter(ImageFilter.MaxFilter(9))).astype(float)


def parts(name):
    art, plain = load('brand', 'icons', name + '.png'), load('brand', 'icons', 'folder_icon.png')
    stray = np.zeros((160, 160, 3))
    if name == 'pictures_folder_icon':
        # This one has a dark bar down its front that belongs to no shape. Every other color goes without it.
        rows, columns = np.where((art[..., :3] == 32).all(2) & (art[..., 3] == 255))
        wide = np.flatnonzero(np.bincount(columns) > 60)
        if len(wide):
            bar = (slice(rows.min() - 2, rows.max() + 3), slice(wide.min() - 2, wide.max() + 3))
            clean = art.copy()
            clean[bar] = plain[bar]
            stray = np.dstack([shrink((clean - art)[..., part]) for part in range(3)])
            art = clean
    rgb, solid = art[..., :3], art[..., 3] >= 250
    light = rgb.max(2)
    fill = np.where((widest((solid & (light <= 3)) * 255) > 0) & solid, 1 - light / np.maximum(widest(light), 1), 0)
    fill = np.where(solid & (light <= 3), 1, fill)
    fill[fill < .12] = 0
    drip = np.clip((rgb[..., 0] - rgb[..., 1:].max(2)) / (DRIP[0] - DRIP[1]), 0, 1)
    drip[drip < .06] = 0
    own = widest((abs(rgb - plain[..., :3]).max(2) > 6) * 255) > 0
    symbol = np.where(own & solid, np.clip(rgb.min(2) / SYMBOL, 0, 1), 0)
    return [np.clip(shrink(part), 0, 1)[..., None] for part in (fill, drip, symbol)] + [stray]


def color_of(text):
    return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], float)


def main(out):
    down = np.clip((np.arange(160) - TOP) / (BOTTOM - TOP), 0, 1)[:, None, None]
    for name in ICONS:
        black, (fill, drip, symbol, stray) = load('Resources', 'icons', name + '.png'), parts(name)
        for color, (top, bottom) in COLORS.items():
            icon = black.copy()
            icon[..., :3] += stray + fill * (color_of(top) * (1 - down) + color_of(bottom) * down)
            if color in DARK_DRIP:
                icon[..., :3] += drip * (np.array(DARK_DRIP[color], float) - DRIP)
            if color in DARK_SYMBOL:
                icon[..., :3] += symbol * (DARK_SYMBOL[color] - SYMBOL)
            Image.fromarray(np.round(np.clip(icon, 0, 255)).astype(np.uint8)).save(
                os.path.join(out, f'{color}_{name}.png'), optimize=True)


main(sys.argv[1])
