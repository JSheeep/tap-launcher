"""Draws everything with the logo on it: the app icon, the installer's picture, and the two pictures for GitHub.
Run from the top folder. Needs Pillow and Playwright with Chromium."""
import base64, io, pathlib
from PIL import Image
from playwright.sync_api import sync_playwright

INK, PAPER = '#1b1b1c', '#ffffff'

def icon(px, dark=False):
    """Lines from everywhere, meeting in the typing cursor. Fewer and heavier when it's small. Dark is for a dark taskbar."""
    if px <= 20:   xs, w, cursor, faint = (-2, 48, 98), 6.5, 12, '#77777c'
    elif px <= 24: xs, w, cursor, faint = (-4, 22, 48, 74, 100), 5, 10, '#8a8a90'
    elif px <= 48: xs, w, cursor, faint = [48 + i * 17 for i in range(-4, 5)], 3, 7, '#a9a9ae'
    else:          xs, w, cursor, faint = [48 + i * 11.5 for i in range(-6, 7)], 2.1, 5.2, '#cfcfd3'
    ink, top, low, edge = ('#f6f6f7', '#3a3a3e', '#262629', '#55555b') if dark else (INK, PAPER, '#e2e2e4', '#b9b9bd')
    if dark: faint = '#77777d' if px > 24 else '#96969c'
    lines = ''.join(f'<path d="M{x} 2C{x} 37 48 29 48 60" fill="none" stroke="url(#l)" stroke-width="{w}"/>' for x in xs if x != 48)
    m = 6 if px > 48 else 3  # small icons use more of their square
    k = (96 - 2 * m) / 84
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="{px}" height="{px}" viewBox="0 0 96 96"><defs>
<linearGradient id="t" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{top}"/><stop offset="1" stop-color="{low}"/></linearGradient>
<linearGradient id="l" gradientUnits="userSpaceOnUse" x1="0" y1="6" x2="0" y2="54"><stop offset="0" stop-color="{faint}"/><stop offset="1" stop-color="{ink}"/></linearGradient>
<clipPath id="c"><rect x="6.5" y="6.5" width="83" height="83" rx="18.5"/></clipPath></defs>
<g transform="translate({m} {m}) scale({k:.5f}) translate(-6 -6)"><rect x="6" y="6" width="84" height="84" rx="19" fill="url(#t)"/><g clip-path="url(#c)">{lines}
<rect x="{48 - w / 2}" y="2" width="{w}" height="58" fill="url(#l)"/><rect x="{48 - cursor / 2}" y="55" width="{cursor}" height="23" fill="{ink}"/></g>
<rect x="6.5" y="6.500" width="83" height="83" rx="18.5" fill="none" stroke="{edge}"/></g></svg>'''

def rays(w, h, cx, cy, n, spread):
    top = lambda i: cx + (i - (n - 1) / 2) * spread
    lines = ''.join(f'<path d="M{top(i):.1f} -4C{top(i):.1f} {cy * .62:.1f} {cx} {cy * .46:.1f} {cx} {cy}" fill="none" stroke="url(#ray)" stroke-width="1.5"/>' for i in range(n))
    return f'''<svg width="{w}" height="{h}" viewBox="0 0 {w} {h}" style="position:absolute;inset:0"><defs><linearGradient id="ray" gradientUnits="userSpaceOnUse" x1="0" y1="0" x2="0" y2="{cy}">
<stop offset="0" stop-color="#3a3a3e"/><stop offset=".7" stop-color="#8a8a90"/><stop offset="1" stop-color="#f2f2f3"/></linearGradient></defs>{lines}</svg>'''

G = dict(chat='M4 5h16v11H11l-4 4v-4H4z', code='M8 8l-4 4 4 4M16 8l4 4-4 4', screen='M3 5h18v11H3zM8 20h8M12 16v4', head='M4 14v-2a8 8 0 0 1 16 0v2M4 14h3v6H4zM17 14h3v6h-3z',
         pad='M7 8h10a5 5 0 0 1 0 9l-2-2H9l-2 2a5 5 0 0 1 0-9zM8 11v3M6.5 12.5h3M16 12.5h.01', app='M3 5h13v10H3zM8 15v4h13V9h-5', web='M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M3 12h18M12 3c3.5 4 3.5 14 0 18M12 3c-3.5 4-3.5 14 0 18',
         gear='M4 7h9M17 7h3M15 5a2 2 0 1 0 0 4a2 2 0 0 0 0-4M4 17h3M11 17h9M9 15a2 2 0 1 0 0 4a2 2 0 0 0 0-4')
glyph = lambda g, n, c='#a3a3a8': f'<svg width="{n}" height="{n}" viewBox="0 0 24 24" fill="none" stroke="{c}" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="{G[g]}"/></svg>'

def launcher(width, zoom, typed, rows, hints, chip=None, chips=()):
    """The app as it looks, in dark mode."""
    out = ''
    for i, (g, name, right) in enumerate(rows):
        under = '<div class="chips">' + ''.join(f'<span>{glyph(a, 15)}{b}</span>' for a, b in chips) + '</div>' if chips and i == 0 else ''
        out += f'<div class="row{" on" if i == 0 else ""}"><div class="line"><i>{glyph(g, 19)}</i><b>{name}</b><em>{right}</em></div>{under}</div>'
    inside = f'<span class="in">{glyph(chip[0], 17, "#ededee")}{chip[1]}</span>' if chip else ''
    keys = ''.join(f'<span>{a} <u>{b}</u></span>' for a, b in hints)
    return f'<div class="app" style="width:{width}px;zoom:{zoom}"><div class="box">{inside}<span>{typed}</span><s></s></div><div class="list">{out}</div><div class="foot">{keys}</div></div>'

fonts = ''.join(f"@font-face{{font-family:Geist;font-weight:{w};src:url(data:font/ttf;base64,{base64.b64encode(pathlib.Path(f'src/fonts/Geist-{n}.ttf').read_bytes()).decode()})}}" for n, w in (('Regular', 400), ('Medium', 500), ('SemiBold', 600)))
CSS = fonts + '''*{box-sizing:border-box}body{margin:0;font-family:Geist;color:#ededee;-webkit-font-smoothing:antialiased}b{font-weight:500}em,i,u,s{font-style:normal;text-decoration:none}
.app{background:#1b1b1c;border:1px solid #47484b;border-radius:12px;box-shadow:0 22px 60px rgba(0,0,0,.45);overflow:hidden;position:relative}
.box{height:56px;display:flex;align-items:center;padding:0 18px;font-size:18px}.box s{width:1.5px;height:21px;background:#ededee;margin-left:1px}
.in{display:flex;align-items:center;gap:8px;height:32px;padding:0 11px 0 8px;margin:0 11px 0 -6px;border-radius:8px;background:#343437;font-size:14px;font-weight:500}
.list{border-top:1px solid #323234;padding:8px}.row{border-radius:8px;position:relative}.on{background:#343437}.on:before{content:"";position:absolute;left:0;top:calc(50% - 8px);width:3px;height:16px;border-radius:2px;background:#ededee}
.line{height:38px;display:flex;align-items:center;padding:0 10px;font-size:14px}.line i{width:24px;display:flex;justify-content:center;margin-right:12px}.line em{margin-left:auto;font-size:13px;color:#a3a3a8}
.chips{display:flex;gap:6px;padding:1px 10px 12px 46px}.chips span{display:flex;align-items:center;gap:7px;height:28px;padding:0 10px 0 8px;border-radius:7px;background:#1b1b1c;font-size:13px;font-weight:500}
.foot{border-top:1px solid #323234;height:36px;display:flex;align-items:center;justify-content:flex-end;gap:18px;padding:0 18px;font-size:12px;color:#a3a3a8}.foot u{color:#ededee;margin-left:5px}'''

ask = launcher(600, 1.1, 'plan my week', [('chat', 'Ask “plan my week”', 'New chat'), ('code', 'Start a Code session with it', 'Claude Code')], [('Back', 'Esc'), ('Ask', 'Enter')], chip=('chat', 'Claude'))
game = launcher(600, 1.12, 'game', [('pad', 'Game', 'Scene'), ('gear', 'Game Mode', 'Windows settings'), ('web', 'Search the web for “game”', '')], [('More', 'Ctrl K'), ('Start', 'Enter')],
                chips=[('screen', 'HDR on'), ('screen', '180 Hz'), ('head', 'Headset'), ('app', 'Steam'), ('app', 'Discord')])
HERO = f'<div style="position:relative;width:1200px;height:560px;background:linear-gradient(180deg,#1d1d1f,#121213);overflow:hidden">{rays(1200, 560, 600, 236, 31, 44)}<div style="position:absolute;left:270px;top:236px">{ask}</div></div>'
SHARE = f'''<div style="position:relative;width:1280px;height:640px;background:linear-gradient(180deg,#1d1d1f,#121213);overflow:hidden">{rays(1280, 640, 640, 214, 33, 44)}<div style="position:absolute;left:304px;top:214px">{game}</div>
<div style="position:absolute;left:64px;bottom:40px;display:flex;align-items:center;gap:15px">{icon(256).replace('width="256" height="256"', 'width="54" height="54"')}<span style="font-size:34px;font-weight:500;letter-spacing:-.9px">Winnow</span></div>
<div style="position:absolute;right:64px;bottom:50px;font-size:24px">Press Win. <span style="color:#a3a3a8">Find it now.</span></div></div>'''
SIDE = f'<div style="position:relative;width:164px;height:314px;background:linear-gradient(180deg,#1d1d1f,#121213);overflow:hidden">{rays(164, 314, 82, 176, 15, 17)}<div style="position:absolute;left:80px;top:174px;width:4px;height:34px;background:#f2f2f3"></div></div>'

with sync_playwright() as p:
    b = p.chromium.launch()
    def shot(html, w, h, scale=1, clear=False):
        page = b.new_page(viewport={'width': w, 'height': h}, device_scale_factor=scale)
        page.set_content(f'<style>{CSS}</style>{html}')
        page.evaluate('document.fonts.ready')
        im = Image.open(io.BytesIO(page.screenshot(omit_background=clear))).convert('RGBA' if clear else 'RGB')
        page.close()
        return im
    sizes = (256, 128, 64, 48, 40, 32, 24, 20, 16)
    for name, dark in (('winnow', False), ('winnow-dark', True)):
        drawn = [shot(f'<div style="line-height:0">{icon(n, dark)}</div>', n, n, clear=True) for n in sizes]
        drawn[0].save(f'assets/{name}.ico', sizes=[(n, n) for n in sizes], append_images=drawn[1:])
    pathlib.Path('assets/winnow.svg').write_text(icon(512))
    shot(f'<div style="line-height:0">{icon(512)}</div>', 512, 512, clear=True).save('assets/winnow.png')
    shot(HERO, 1200, 560, 2).save('assets/hero.png', optimize=True)
    shot(SHARE, 1280, 640).save('assets/share.png', optimize=True)
    shot(SIDE, 164, 314).save('installer/side.bmp')
    b.close()
