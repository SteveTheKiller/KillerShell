"""The landing sites' themes that change as a whole with their color, written into the shared landing-paper.css.

  python scripts/make-theme-css.py           writes them
  python scripts/make-theme-css.py --check   only compares: the file is up to date, Bruised's red, green and blue are value for
                                             value what the sites had as Blood, Greed and Cyanotic, and Sepulchre's teal is
                                             what ks.css has for the theme

The values are KillerUI's (Themes/<Theme>.xaml and Themes/Accents/<Theme>, in the folder beside this one). THEMES below has one
entry for each theme, and another theme is one more entry.

Four of Bruised's are the sites' own, and no palette has them: the two borders, the line that is dragged and the softer text.
Red, green and blue keep theirs. The other five follow the same rules: the border is the menu's, the dragged line is 4 lighter,
and the softer text has the three's mean lightness and strength in the pane's hue.
"""
import math, pathlib, re, sys

REPO = pathlib.Path(__file__).resolve().parent.parent
PALETTES, CSS = REPO.parent / 'KillerUI' / 'Themes', REPO / 'shell-landing' / 'landing-paper.css'
COLORS = ('red', 'orange', 'yellow', 'green', 'teal', 'blue', 'purple', 'magenta')

# What the sites had for the three before they became one theme. Visitors who picked one of them keep these.
OLD = {
    'red': dict(bg='#4c2328', canvas='#4c2328', surface='#2c1012', panel='#2c1012', sidebar='#240c0d', chrome='#240c0d', modal='#160607',
                border='#361619', dragline='#3e1e21', text='#fffde8', text2='#b09e9c', muted='#f8c99e', danger='#ff6666', accent='#f8c99e',
                btn='var(--accent)', grain='.32', **{'pane-border': '#3a1a1d', 'footer-text': '#b09e9c', 'accent-text': '#2c1012', 'btn-text': '#2c1012',
                'sel-top': '#f8c99e', 'sel-foot': '#d0a884', 'sel-text': '#2c1012', 'sel-tint': '30%', 'dot': '#73000e'}),
    'green': dict(bg='#00462d', canvas='#00462d', surface='#002e1c', panel='#002e1c', sidebar='#002115', chrome='#002115', modal='#00140c',
                  border='#07371f', dragline='#0b3b23', text='#fffde8', text2='#b4b7aa', muted='#e0d49a', danger='#ff6666', accent='#e0d49a',
                  btn='var(--accent)', grain='.26', **{'pane-border': '#07371f', 'footer-text': '#b4b7aa', 'accent-text': '#002e1c', 'btn-text': '#002e1c',
                  'sel-top': '#e0d49a', 'sel-foot': '#bcb281', 'sel-text': '#002e1c', 'sel-tint': '30%', 'dot': '#004d32'}),
    'blue': dict(bg='#003a5a', canvas='#003a5a', surface='#00263a', panel='#00263a', sidebar='#001a28', chrome='#001a28', modal='#000f1a',
                 border='#093250', dragline='#0d3654', text='#fffde8', text2='#adb4bb', muted='#e0d49a', danger='#ff6666', accent='#e0d49a',
                 btn='var(--accent)', grain='.26', **{'pane-border': '#093250', 'footer-text': '#adb4bb', 'accent-text': '#00263a', 'btn-text': '#00263a',
                 'sel-top': '#e0d49a', 'sel-foot': '#bcb281', 'sel-text': '#00263a', 'sel-tint': '30%', 'dot': '#003450'}),
}
SITES_OWN = ('border', 'pane-border', 'dragline', 'text2', 'footer-text', 'dot')   # these three keep theirs, no palette has them


def channels(color): return [int(color[i:i + 2], 16) for i in (1, 3, 5)]


def oklch(color):
    r, g, b = (v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in (c / 255 for c in channels(color)))
    l, m, s = (v ** (1 / 3) for v in (.4122214708 * r + .5363325363 * g + .0514459929 * b, .2119034982 * r + .6806995451 * g + .1073969566 * b,
                                      .0883024619 * r + .2817188376 * g + .6299787005 * b))
    a, b = 1.9779984951 * l - 2.428592205 * m + .4505937099 * s, .0259040371 * l + .7827717662 * m - .808675766 * s
    return .2104542553 * l + .793617785 * m - .0040720468 * s, math.hypot(a, b), math.atan2(b, a)


def from_oklch(light, strength, hue):
    a, b = strength * math.cos(hue), strength * math.sin(hue)
    l, m, s = ((light + x * a + y * b) ** 3 for x, y in ((.3963377774, .2158037573), (-.1055613458, -.0638541728), (-.0894841775, -1.291485548)))
    rgb = (4.0767416621 * l - 3.3077115913 * m + .2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s,
           -.0041960863 * l - .7034186147 * m + 1.707614701 * s)
    return '#' + ''.join('%02x' % round(255 * max(0, min(1, v * 12.92 if v <= .0031308 else 1.055 * max(v, 0) ** (1 / 2.4) - .055))) for v in rgb)


def palette(theme, color):
    """The theme's own file has its first color. Another color's file has what differs from it."""
    parts = [PALETTES / (theme.title() + '.xaml')]
    if color != THEMES[theme]['first']: parts.append(PALETTES / 'Accents' / theme.title() / (color.title() + '.xaml'))
    found = {}
    for part in (p.read_text('utf-8-sig') for p in parts):
        found.update({k: '#' + v[-6:].lower() for k, v in re.findall(r'<SolidColorBrush\b[^>]*?x:Key="(\w+)"[^>]*?Color="#(\w+)"', part)})
        for key, stops in re.findall(r'<LinearGradientBrush\b[^>]*?x:Key="(\w+)"[^>]*>(.*?)</LinearGradientBrush>', part, re.S):
            found[key] = ['#' + v[-6:].lower() for v in re.findall(r'Color="#(\w+)"', stops)]
    return found


def bruised(p, color):
    v = {'bg': p['PaneBrush'], 'canvas': p['PaneBrush'], 'surface': p['SurfaceBrush'], 'panel': p['SurfaceBrush'], 'sidebar': p['BackgroundBrush'],
         'chrome': p['BackgroundBrush'], 'modal': p['MenuBackgroundBrush'], 'text': p['TextBrush'], 'muted': p['MutedTextBrush'], 'danger': p['DangerRed'],
         'accent': p['PrimaryBrush'], 'accent-text': p['OnPrimaryBrush'], 'btn': 'var(--accent)', 'btn-text': p['OnPrimaryBrush'],
         'sel-top': p['SelectionBg'][0], 'sel-foot': p['SelectionBg'][-1], 'sel-text': p['SelectionFg'], 'sel-tint': '30%',
         # Red's cream comes with red's grain.
         'grain': '.32' if p['PrimaryBrush'] == OLD['red']['accent'] else '.26'}
    if color in OLD: v.update({k: OLD[color][k] for k in SITES_OWN})
    else:
        three = [oklch(OLD[c]['text2']) for c in OLD]
        soft = from_oklch(sum(x[0] for x in three) / 3, sum(x[1] for x in three) / 3, oklch(p['PaneBrush'])[2])
        v.update({'border': p['MenuBorderBrush'], 'pane-border': p['MenuBorderBrush'], 'text2': soft, 'footer-text': soft, 'dot': p['PaneBrush'],
                  'dragline': '#' + ''.join('%02x' % min(255, c + 4) for c in channels(p['MenuBorderBrush']))})
    return v


def sepulchre(p, color):
    window = 'linear-gradient(90deg,%s 0%%,%s 100%%)' % tuple(p['BackgroundBrush'])
    return {'sidebar': window, 'chrome-bg': window, 'tab-edge': 'rgba(%d,%d,%d,.42)' % tuple(channels(p['AccentLogo'])),
            'accent': p['PrimaryBrush'], 'btn': p['PrimaryBrush'], 'sel-top': p['SelectionBg'][0], 'sel-foot': p['SelectionBg'][-1],
            'sel-text': p['SelectionFg'], 'sel-tint': '14%' if p['SelectionFg'] == '#ffffff' else '30%', 'dot': p['PaneBrush']}


# first: the color without a mark on html. own: the first color stands in each site's own stylesheet, and only the others are
# written. pick: the palette's color for the buttons that pick one. always: what all eight have and no palette does.
THEMES = {
    'bruised': dict(first='red', own=False, values=bruised, pick='SelectionAccent', always={'tab-edge': 'rgb(255 255 255 / 27%)', 'fade': 'rgb(0 0 0 / 60%)'},
                    about=['One theme in eight colors, which were Blood (red), Greed (green), Cyanotic (blue) and five new ones. The color stands in',
                           'data-bruised on html, and without one it is red. Written by KillerShell\'s scripts/make-theme-css.py from KillerUI\'s palettes,',
                           'never by hand. The accent is cream in most of them, so the colors to pick have their own, over what a page\'s script sets.']),
    'sepulchre': dict(first='teal', own=True, values=sepulchre, pick='PrimaryBrush', always={},
                      about=['Eight colors too, in data-sepulchre on html. Teal is the theme as each site\'s own stylesheet has it, and the others are',
                             'what differs from it. The window\'s gradient is --sidebar on some sites and --chrome-bg on others, so both are here.']),
}


def marks(theme): return f'/* ---- {theme.title()} ---- */', f'/* ---- End of {theme.title()} ---- */'


def block(theme):
    t = THEMES[theme]
    rows = [marks(theme)[0], '/* ' + '\n   '.join(t['about']) + ' */']
    if t['always']: rows.append(f'html[data-theme="{theme}"] {{ ' + ' '.join(f'--{k}: {v};' for k, v in t['always'].items()) + ' }')
    for color in COLORS:
        p = palette(theme, color)
        values, pick, first = t['values'](p, color), p[t['pick']], color == t['first']
        where = f'html[data-theme="{theme}"]' + ('' if first else f'[data-{theme}="{color}"]')
        dot = values.pop('dot')
        if not (first and t['own']):
            rows.append(where + ' { ' + ' '.join(f'--{k}: {v};' for k, v in values.items()) + ' }')
            rows.append(('' if first else f'html[data-{theme}="{color}"] ') + f'.sw-{theme} {{ background: {dot}; --sw-accent: {values["accent"]}; }}')
        rows.append(f'html[data-theme="{theme}"] .acc[data-accent="{color}"], {where} #accentToggle {{ background: {pick} !important; color: {pick} !important; }}')
    return '\n'.join(rows + [marks(theme)[1]])


def seen(css, theme, color):
    """What a page gets for a color: every rule that fits, in the order they stand."""
    found = {}
    for where, body in re.findall(r'([^{}]+)\{([^{}]*)\}', re.sub(r'/\*.*?\*/', '', css, flags=re.S)):
        where = where.strip()
        if where in (f'html[data-theme="{theme}"]', f'html[data-theme="{theme}"][data-{theme}="{color}"]'):
            found.update({k.strip()[2:]: v.strip() for k, v in (x.split(':', 1) for x in body.split(';') if ':' in x)})
        if where in (f'.sw-{theme}', f'html[data-{theme}="{color}"] .sw-{theme}'): found['dot'] = re.search(r'background: ?(#\w+)', body)[1]
    return found


def written(css, theme):
    start, end = marks(theme)
    return css[css.index(start):css.index(end) + len(end)] if start in css and end in css else ''


def main():
    css = CSS.read_bytes().decode('utf-8')
    line = '\r\n' if '\r\n' in css else '\n'
    if '--check' in sys.argv:
        wrong = [f'bruised {c} --{k} is {seen(css, "bruised", c).get(k)}, was {v}' for c in OLD for k, v in OLD[c].items() if seen(css, 'bruised', c).get(k) != v]
        site = seen((CSS.parent / 'ks.css').read_text('utf-8') + css, 'sepulchre', 'teal')
        teal = sepulchre(palette('sepulchre', 'teal'), 'teal')
        del teal['chrome-bg']   # this site's gradient is in --sidebar
        wrong += [f'sepulchre teal --{k} is {site.get(k)}, and KillerUI has {v}' for k, v in teal.items() if (site.get(k) or '').lower() != v]
        wrong += [f'{t.title()} in landing-paper.css is not KillerUI\'s' for t in THEMES if written(css, t).replace('\r\n', '\n') != block(t)]
        print('\n'.join(wrong[:12]) or 'The old colors are what they were, and all the others are KillerUI\'s.')
        return 1 if wrong else 0
    before = 'html[data-theme] { --sel-fill:'   # the line that puts the fills together from what stands above it
    for theme in THEMES:
        has, new = written(css, theme), block(theme).replace('\n', line)
        css = css.replace(has, new) if has else css.replace(before, new + line + before, 1)
        assert new in css
    CSS.write_bytes(css.encode('utf-8'))
    print(f'{", ".join(t.title() for t in THEMES)} in {len(COLORS)} colors each, in {CSS.name}')
    return 0


sys.exit(main())
