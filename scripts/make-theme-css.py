"""The landing sites' themes that change as a whole with their color, written into the shared landing-paper.css.

  python scripts/make-theme-css.py           writes them
  python scripts/make-theme-css.py --check   only compares: the file is up to date, Bruised's red, green and blue are value for
                                             value what the sites had as Blood, Greed and Cyanotic, and Sepulchre's teal is
                                             what ks.css has for the theme
  ... --from <Themes folder> --to <file>     with colors that aren't in KillerUI yet, into a copy of the file

The values are KillerUI's (Themes/<Theme>.xaml and Themes/Accents/<Theme>, in the folder beside this one). THEMES below has one
entry for each theme, and another theme is one more entry.

Four of Bruised's are the sites' own, and no palette has them: the two borders, the line that is dragged and the softer text.
Red, green and blue keep theirs. The other five follow the same rules: the border is the menu's, the dragged line is 4 lighter,
and the softer text has the three's mean lightness and strength in the pane's hue.

A theme can have a light window and dark panes (Themes/Panes/<Theme>/<Color>.xaml has the panes' colors). Then html has the
window's colors, for the bar, the menus and the footer, and .content has the pane's, for everything on the page.
"""
import math, pathlib, re, sys

REPO = pathlib.Path(__file__).resolve().parent.parent
def given(name, usual): return pathlib.Path(sys.argv[sys.argv.index(name) + 1]) if name in sys.argv else usual


PALETTES, CSS = given('--from', REPO.parent / 'KillerUI' / 'Themes'), given('--to', REPO / 'shell-landing' / 'landing-paper.css')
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


def pane_file(theme, color): return PALETTES / 'Panes' / theme.title() / (color.title() + '.xaml')


def palette(theme, color, pane=False):
    """The theme's own file has its first color. Another color's file has what differs from it, and so has its panes' file."""
    parts = [PALETTES / (theme.title() + '.xaml')]
    if pane: parts.append(pane_file(theme, color))
    elif color != THEMES[theme]['first']: parts.append(PALETTES / 'Accents' / theme.title() / (color.title() + '.xaml'))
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


# What the sites had for Malaise and Ectoplasm and the palettes have otherwise. Visitors who picked one keep these as Delirium's teal and purple.
WERE = {'teal': {'modal': '#262b2d', 'danger': '#ff5b67', 'accent-text': '#292c31', 'btn-text': '#292c31', 'grain': '0.3', 'fade': 'rgba(0,0,0,0.58)'},
        'purple': {'modal': '#383838', 'tab-edge': 'rgba(234,217,0,.42)', 'danger': '#ff5a67', 'accent-text': '#1e1f22', 'btn-text': '#1e1f22', 'grain': '0.28', 'fade': 'rgba(0,0,0,0.58)'}}


def delirium(p, color):
    """The sites' own way from the palette's keys, the same for what was Delirium (red), Malaise (teal) and Ectoplasm (purple)."""
    stops = p['BackgroundBrush']
    window = 'linear-gradient(90deg,' + ','.join(f'{c} {round(100 * i / (len(stops) - 1))}%' for i, c in enumerate(stops)) + ')'
    page = p.get('ContentPaneBrush', p['PaneBrush'])
    return {'bg': page, 'canvas': page, 'panel': page, 'surface': p['SurfaceBrush'], 'chrome': p['SurfaceBrush'], 'sidebar': window, 'chrome-bg': window,
            'modal': p['MenuBackgroundBrush'], 'border': p['CardBorderBrush'], 'pane-border': p['PaneBorderBrush'], 'dragline': p['PaneBorderBrush'],
            'tab-edge': p['HeaderLineBrush'], 'text': p['TextBrush'], 'text2': p['MutedTextBrush'], 'muted': p['DimTextBrush'], 'footer-text': p['DimTextBrush'],
            'danger': p['DangerRed'], 'accent': p['PrimaryBrush'], 'accent-text': p['SelectionFg'], 'btn': p['PrimaryBrush'], 'btn-text': p['SelectionFg'],
            'sel-top': p['SelectionBg'][0], 'sel-foot': p['SelectionBg'][-1], 'sel-text': p['SelectionFg'], 'sel-tint': '30%', 'dot': stops[0], **WERE.get(color, {})}


def contrast(one, other):
    def light(c): return sum(w * (v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4) for w, v in zip((.2126, .7152, .0722), (x / 255 for x in channels(c))))
    a, b = sorted((light(one), light(other)))
    return (b + .05) / (a + .05)


def mourning(p, color, back='PaneBrush'):
    ink, words = p.get('AccentFillBrush', p['SelectionBg'][0]), p['OnPrimaryBrush']
    return {'bg': p[back], 'canvas': p[back], 'surface': p['SurfaceBrush'], 'panel': p['SurfaceBrush'], 'sidebar': p['BackgroundBrush'], 'chrome': p['BackgroundBrush'],
            'chrome-bg': p['BackgroundBrush'], 'modal': p['MenuBackgroundBrush'], 'border': p['MenuBorderBrush'], 'pane-border': p['PaneBorderBrush'], 'dragline': p['PaneBorderBrush'],
            'tab-edge': 'rgba(%d,%d,%d,.42)' % tuple(channels(p['AccentLogo'])), 'text': p['TextBrush'], 'text2': p['DimTextBrush'], 'muted': p['MutedTextBrush'],
            'footer-text': p['TextFooter'], 'danger': p['DangerRed'], 'accent': p['PrimaryBrush'], 'accent-text': max(words, '#ffffff', key=lambda c: contrast(c, p['PrimaryBrush'])),
            'btn': ink, 'btn-text': words, 'marker-ink': ink, 'sel-top': p['SelectionBg'][0], 'sel-foot': p['SelectionBg'][-1], 'sel-text': p['SelectionFg'],
            'sel-tint': '30%', 'dot': p['BackgroundBrush']}


# What html has put together from its own colors, once more from the pane's. The words have to say so too, they inherit a finished color.
PANE_AGAIN = {'sel-fill': 'linear-gradient(180deg, var(--sel-top), var(--sel-foot))', 'sel-hover': 'linear-gradient(rgb(255 255 255 / var(--sel-tint)) 0 0), var(--sel-fill)',
              'accent-dim': 'color-mix(in srgb, var(--accent) 16%, transparent)', 'scroll-thumb': 'var(--accent)',
              'scroll-thumb-hover': 'color-mix(in srgb, var(--accent) 82%, var(--text))', 'key-paper': 'color-mix(in srgb, var(--text) 18%, var(--bg))',
              'key-faded': 'color-mix(in srgb, var(--text) 5%, transparent)'}


def with_panes(theme, color, where):
    """The rules a color with a light window and dark panes has besides its own colors."""
    p = palette(theme, color, pane=True)
    values = THEMES[theme]['values'](p, color)
    del values['dot']
    return [where + ' .content { ' + ' '.join(f'--{k}: {v};' for k, v in {**values, **PANE_AGAIN}.items()) + ' color: var(--text); }']


def heads(theme, color, where):
    """Headings of tables in the window's color or the apps' gray, where the other themes have the selection's."""
    p = palette(theme, color)
    top, words = p.get('TableHeadPaperBrush', '#a1a1a1'), p['OnPrimaryBrush']
    light, strength, hue = oklch(top)
    return f'{where} :is(#paper, .spec-table, .engine-doc table) th {{ --sel-top: {top}; --sel-foot: {from_oklch(light - .07, strength, hue)}; --sel-text: {words}; --sel-fill: linear-gradient(180deg, var(--sel-top), var(--sel-foot)); }}'


def light_windows(theme):
    """What a light window takes from Light: no shadow behind dark words, and edges that can be seen on light paper."""
    colors = [c for c in COLORS if pane_file(theme, c).exists()]
    if not colors: return []
    on = f'html[data-theme="{theme}"]:is(' + ', '.join(f'[data-{theme}="{c}"]' for c in colors) + ')'
    words = palette(theme, colors[0])['OnPrimaryBrush']
    return [f'{on} body {{ --marker-name: {words}; }}',
            f'{on} :is(.topbar, .statusbar) :is(#paper, .wm-logo, .tb-nav a, .tb-mcp-accent, .tb-more-menu > a) {{ text-shadow: none; }}',
            f'{on} :is(#paper, .swatch, .acc, .acc-toggle, .lang-toggle, .lang-flag) {{ --rim: linear-gradient(to bottom right, rgb(255 255 255 / 70%) 50%, rgb(0 0 0 / 40%) 50%); }}',
            f'{on} :is(#paper, .swatch, .acc)[aria-pressed="true"] {{ --ring: {words}; }}',
            f'@supports selector(&) {{ {on} :is(#paper, .sums-x, .accent-bar .pill .x):not(:hover, :focus-visible, :active) {{ color: var(--danger) !important; }} }}']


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
    'mourning': dict(first='purple', own=False, values=mourning, pick='TableHeadPaperBrush', always={}, heads=True,
                     about=['Eight colors, in data-mourning on html. Purple is dark and has one set of colors. The other seven have a light window with dark',
                            'words, which is the bar, its menus and the footer, and a dark page with white words: .content has that second set.']),
    'delirium': dict(first='red', own=True, values=delirium, pick='BackgroundBrush', always={}, heads=True,
                     about=['Eight colors, in data-delirium on html. Red is the theme as each site\'s own stylesheet has it, teal was Malaise, purple was',
                            'Ectoplasm, and five are new. A button that picks one shows the window\'s two colors, because the accent is another color.',
                            'The window\'s gradient is --sidebar on some sites and --chrome-bg on others, so both are here.']),
}


def marks(theme): return f'/* ---- {theme.title()} ---- */', f'/* ---- End of {theme.title()} ---- */'


def block(theme):
    t = THEMES[theme]
    rows = [marks(theme)[0], '/* ' + '\n   '.join(t['about']) + ' */']
    if t['always']: rows.append(f'html[data-theme="{theme}"] {{ ' + ' '.join(f'--{k}: {v};' for k, v in t['always'].items()) + ' }')
    for color in COLORS:
        p = palette(theme, color)
        pane = pane_file(theme, color).exists()
        values = t['values'](p, color, 'BackgroundBrush') if pane else t['values'](p, color)
        pick, first = p[t['pick']], color == t['first']
        face, any_case = pick, ''
        # Killendar's buttons say "Red", and its own script only knows one color for each.
        if isinstance(pick, list): face, pick, any_case = 'linear-gradient(' + ', '.join(pick) + ')', pick[0], ' i'
        where = f'html[data-theme="{theme}"]' + ('' if first else f'[data-{theme}="{color}"]')
        dot = values.pop('dot')
        if not (first and t['own']):
            rows.append(where + ' { ' + ' '.join(f'--{k}: {v};' for k, v in values.items()) + ' }')
            rows.append(('' if first else f'html[data-{theme}="{color}"] ') + f'.sw-{theme} {{ background: {dot}; --sw-accent: {values.get("marker-ink", values["accent"])}; }}')
        rows.append(f'html[data-theme="{theme}"] .acc[data-accent="{color}"{any_case}], {where} #accentToggle {{ background: {face} !important; color: {pick} !important; }}')
        if pane: rows += with_panes(theme, color, where)
        if t.get('heads'): rows.append(heads(theme, color, where))
    return '\n'.join(rows + light_windows(theme) + [marks(theme)[1]])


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
        early = [t for t in THEMES if not (PALETTES / 'Accents' / t.title()).exists()]
        for t in early: print(f'{t.title()} isn\'t in {PALETTES} in eight colors yet, so it was not compared.')
        wrong += [f'{t.title()} in landing-paper.css is not KillerUI\'s' for t in THEMES if t not in early and written(css, t).replace('\r\n', '\n') != block(t)]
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
