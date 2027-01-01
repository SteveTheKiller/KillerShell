"""Bruised's eight colors for the landing sites, written into the shared landing-paper.css.

  python scripts/make-bruised-css.py           writes them
  python scripts/make-bruised-css.py --check   only compares: the file is up to date, and red, green and blue are
                                               value for value what the sites had as Blood, Greed and Cyanotic

The values are KillerUI's (Themes/Bruised.xaml and Themes/Accents/Bruised, in the folder beside this one). Four are the
sites' own, and no palette has them: the two borders, the line that is dragged and the softer text. Red, green and blue
keep theirs. The new five follow the same rules: the border is the menu's, the dragged line is 4 lighter, and the softer
text has the three's mean lightness and strength in the pane's hue.
"""
import math, pathlib, re, sys

REPO = pathlib.Path(__file__).resolve().parent.parent
THEMES, CSS = REPO.parent / 'KillerUI' / 'Themes', REPO / 'shell-landing' / 'landing-paper.css'
COLORS = ('red', 'orange', 'yellow', 'green', 'teal', 'blue', 'purple', 'magenta')
START, END = '/* ---- Bruised ---- */', '/* ---- End of Bruised ---- */'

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
ALWAYS = {'tab-edge': 'rgb(255 255 255 / 27%)', 'fade': 'rgb(0 0 0 / 60%)'}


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


def palette(color):
    """The base palette is red. Another color's file has what differs from it."""
    text = (THEMES / 'Bruised.xaml').read_text('utf-8-sig')
    found = {}
    for part in [text] + ([] if color == 'red' else [(THEMES / 'Accents' / 'Bruised' / (color.title() + '.xaml')).read_text('utf-8-sig')]):
        found.update({k: '#' + v[-6:].lower() for k, v in re.findall(r'<SolidColorBrush\b[^>]*?x:Key="(\w+)"[^>]*?Color="#(\w+)"', part)})
        ends = re.search(r'x:Key="SelectionBg".*?</LinearGradientBrush>', part, re.S)
        if ends: found['SelectionBg'] = ['#' + v[-6:].lower() for v in re.findall(r'Color="#(\w+)"', ends[0])]
    return found


def site(color):
    p = palette(color)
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
    return v, p['SelectionAccent']


def block():
    rows = [START,
            '/* One theme in eight colors, which were Blood (red), Greed (green), Cyanotic (blue) and five new ones. The color stands in',
            '   data-bruised on html, and without one it is red. Written by KillerShell\'s scripts/make-bruised-css.py from KillerUI\'s palettes,',
            '   never by hand. The accent is cream in most of them, so the colors to pick have their own, over what a page\'s script sets. */',
            'html[data-theme="bruised"] { ' + ' '.join(f'--{k}: {v};' for k, v in ALWAYS.items()) + ' }']
    for color in COLORS:
        values, pick = site(color)
        where = 'html[data-theme="bruised"]' + ('' if color == 'red' else f'[data-bruised="{color}"]')
        dot = values.pop('dot')
        rows.append(where + ' { ' + ' '.join(f'--{k}: {v};' for k, v in values.items()) + ' }')
        rows.append(('' if color == 'red' else f'html[data-bruised="{color}"] ') + f'.sw-bruised {{ background: {dot}; --sw-accent: {values["accent"]}; }}')
        rows.append(f'html[data-theme="bruised"] .acc[data-accent="{color}"], {where} #accentToggle {{ background: {pick} !important; color: {pick} !important; }}')
    return '\n'.join(rows + [END])


def seen(css, color):
    """What a page gets for a color: every rule that fits, in the order they stand."""
    found = {}
    for where, body in re.findall(r'([^{}]+)\{([^{}]*)\}', re.sub(r'/\*.*?\*/', '', css, flags=re.S)):
        where = where.strip()
        if where in ('html[data-theme="bruised"]', f'html[data-theme="bruised"][data-bruised="{color}"]'):
            found.update({k.strip()[2:]: v.strip() for k, v in (x.split(':', 1) for x in body.split(';') if ':' in x)})
        if where in ('.sw-bruised', f'html[data-bruised="{color}"] .sw-bruised'): found['dot'] = re.search(r'background: (#\w+)', body)[1]
    return found


def main():
    css = CSS.read_bytes().decode('utf-8')
    line = '\r\n' if '\r\n' in css else '\n'
    has = css[css.index(START):css.index(END) + len(END)] if START in css and END in css else ''
    if '--check' in sys.argv:
        wrong = [f'{c} --{k} is {seen(css, c).get(k)}, was {v}' for c in OLD for k, v in OLD[c].items() if seen(css, c).get(k) != v]
        if has.replace('\r\n', '\n') != block(): wrong.append('the colors in landing-paper.css are not those of KillerUI')
        print('\n'.join(wrong[:12]) or 'Red, green and blue are what Blood, Greed and Cyanotic were, and all eight are KillerUI\'s.')
        return 1 if wrong else 0
    new = block().replace('\n', line)
    before = 'html[data-theme] { --sel-fill:'   # the line that puts the fills together from what stands above it
    css = css.replace(has, new) if has else css.replace(before, new + line + before, 1)
    assert new in css
    CSS.write_bytes(css.encode('utf-8'))
    print(f'{len(COLORS)} colors in {CSS.name}')
    return 0


sys.exit(main())
