# The color layers

KillerShell shows its folder, bin and file icons in nine colors. The black ones are pictures, in the folder above and in `small`. The other eight colors have no pictures of their own. For each icon and size there is one picture here that says what a color does to the black one, and `Services/IconColors.cs` puts the color on when the icon is first shown. All of it takes 2.5 MB, where a copy in every color took 11 MB.

Nothing here is edited by hand. `scripts/make-icon-colors.py` makes these pictures from the finished icons.

## Names

`folder_icon.png` belongs to the large picture, 512 pixels wide. `folder_icon_16.png` belongs to `small/folder_icon_16.png`, and so on for 16, 20, 24, 30, 32, 36, 40 and 48.

## What a picture holds

It is a PNG with 8 bits each of red, green, blue and alpha, one column wider than the icon. The four numbers aren't colors.

| Channel | Says, for the pixel in the same place |
| --- | --- |
| Red | How much of it takes the color (the body) |
| Green | How much of it is blood that turns dark on red |
| Blue | How much of it is a symbol that turns dark on yellow |
| Alpha | How far the black picture's own colors ran past the end of their range, where they were cut off |

In red, green and blue, 43 is nothing and 213 is all of the pixel. Along an edge a shrunk drawing runs a little past both ends, so there is room below and above. In alpha, 160 is nothing lost, 150 is ten levels too dark to be written down, and 165 is five too bright.

The last column is about the whole row:

| Channel | Says |
| --- | --- |
| Red | How far down the color's gradient the row is, from 0 at the top color to 255 at the bottom one |
| Green | 255 when the symbol turns dark on every color, as the print on the bin does. 0 when it only does on yellow |
| Blue, alpha | Nothing. They are 0 and 255 |

## How the color goes on

For each of a pixel's three colors, with the black picture's value counted as much as the pixel is solid (`value * alpha / 255`):

1. Where that value is 0, or as high as the pixel's alpha allows, add what was lost (alpha less 160).
2. Add the body's part of the gradient's color in that row.
3. On red, add the blood's part of the way from the blood (215, 28, 28) to the dark blood (92, 0, 8).
4. On yellow, or where the last column says always, add the symbol's part of the way from its light gray (223) to its dark one (20).
5. Divide by the alpha again, and keep the result between 0 and 255. The alpha stays as it is in the black picture.

A pixel with none of the four is left alone, so the outline, the shadow and the blood are the black picture's own.

A new color needs only its two ends. Whether it darkens the blood or the symbol is a matter of what can be seen on it.

## A new icon

It needs the finished icon in black and in the eight colors, in all nine sizes, under the set's names. Then:

    python scripts/make-icon-colors.py <the icon set's folder> <icon>

The colored pictures have to be the same drawing as the black one: the same outline, shadow and alpha, with the body in a gradient from the color's top to its bottom, dark blood on red only, and a dark symbol on yellow only, or on every color for an icon whose name starts with `bin_`. Anything else a color changes would be lost. The script prints how far the result is from the finished pictures, and `IconColorsTests` holds the app to it.

## How close it comes

Measured against the finished pictures of 52 icons in eight colors, in levels of 255:

| Size | On average | Pixels more than 4 off | Furthest |
| --- | --- | --- | --- |
| 16, 20 and 24 | 0.04 | none | 2 |
| 30 to 48 | 0.57 | 0.3 of 100 | 17 |
| 512 | 0.71 | 0.8 of 100 | 29 |

The finished pictures hold at most 256 colors each, chosen for each one on its own. That alone puts the large ones 0.75 levels from the drawings they come from.
