#!/usr/bin/env python3
"""The menus' fonts for a language written with Chinese characters (src/Triforge/Languages/zh-CN.po).

Triforge's own fonts have none. This tool puts, in one font file each, the Latin letters of Triforge's font and the Chinese characters of a
Noto font of the same kind, at the measures of Triforge's: the menus keep their lines and their places.
  HanText.ttf   Inter + Noto Sans SC     the menus' text: the characters of the translations, and the 3,755 most common ones (level 1 of
                                         GB 2312), for the mods' own texts
  HanTitle.ttf  Fraunces + Noto Serif SC the titles and the world map's names: the characters of the translations (a title with another one is
                                         written with the text's font: UiPainter)
It writes their .spritefont files too, with the letters each one holds. To be run again when a translation brings a character they lack
(tools/texts.py --check says so).

Usage: python tools/han_fonts.py        (needs fontTools; the Noto fonts are downloaded once in local/fonts, their SHA-256 checked)
"""
import glob, hashlib, os, re, sys, urllib.request

from fontTools.misc.transform import Transform
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONTS = os.path.join(ROOT, 'src', 'Triforge', 'Content', 'Fonts')
LANGUAGES = os.path.join(ROOT, 'src', 'Triforge', 'Languages')
PLACES = os.path.join(ROOT, 'src', 'Triforge.Presentation', 'Hd', 'MapPlaceNames.cs')
CACHE = os.path.join(ROOT, 'local', 'fonts')
NOTO = 'https://github.com/notofonts/noto-cjk/raw/'
SANS = ('NotoSansSC-Regular.otf', NOTO + '165c01b46ea533872e002e0785ff17e44f6d97d8/Sans/SubsetOTF/SC/NotoSansSC-Regular.otf',
        'faa6c9df652116dde789d351359f3d7e5d2285a2b2a1f04a2d7244df706d5ea9')
SERIF = ('NotoSerifSC-Black.otf', NOTO + '9b0f1436e455d902de067a2501422e5dc71ad16b/Serif/SubsetOTF/SC/NotoSerifSC-Black.otf',
         '91dde57622845beeb663f300813999febdb7fcd5e451bde199d7c954a9740cb4')

LATIN = [(32, 126), (160, 383), (536, 539), (8211, 8222), (8226, 8226), (8230, 8230), (8470, 8470), (8592, 8595), (8249, 8250), (9670, 9670)]
# what a Chinese text is written with beside its characters: its own punctuation, its wide signs
SIGNS = '　、。〈〉《》「」『』【】〔〕・！（），－．／：；？［］｛｝～￥'


def is_han(c):
    return '\u3400' <= c <= '\u9fff' or '\uf900' <= c <= '\ufaff'


def translations():
    """The texts of every language written with Chinese characters: {English: translation}."""
    out = {}
    for f in glob.glob(os.path.join(LANGUAGES, '*.po')):
        text = open(f, encoding='utf-8').read()
        if any(is_han(c) for c in text):
            for en, said in re.findall(r'^msgid "(.*)"\nmsgstr "(.*)"$', text.replace('\r', ''), re.M):
                out[en] = said
    return out


def common():
    """The 3,755 most common characters (GB 2312, level 1: its rows 16 to 55)."""
    out = set()
    for row in range(16, 56):
        for cell in range(1, 95):
            try:
                out.add(bytes((0xa0 + row, 0xa0 + cell)).decode('gb2312'))
            except UnicodeDecodeError:
                pass
    return out


def noto(font):
    name, url, sha = font
    path = os.path.join(CACHE, name)
    if not os.path.exists(path):
        os.makedirs(CACHE, exist_ok=True)
        urllib.request.urlretrieve(url, path)
    if hashlib.sha256(open(path, 'rb').read()).hexdigest() != sha:
        sys.exit(f'{path}: not the font expected (its SHA-256)')
    return TTFont(path)


def merge(latin, han, wanted, name, out):
    """latin (a TrueType font of Triforge's) with the glyphs of han for the characters wanted that it lacks; those neither has are said."""
    base = TTFont(os.path.join(FONTS, latin))
    if 'fvar' in base:
        base = instancer.instantiateVariableFont(base, {a.axisTag: a.defaultValue for a in base['fvar'].axes})
    keep = [c for a, b in LATIN for c in range(a, b + 1)]
    opt = subset.Options(layout_features=['kern'], name_IDs=[], notdef_outline=True, hinting=False, drop_tables=['MVAR', 'STAT', 'DSIG'])
    cut = subset.Subsetter(opt)
    cut.populate(unicodes=keep)
    cut.subset(base)

    source = noto(han)
    glyphs, names = source.getGlyphSet(), source.getBestCmap()
    scale = base['head'].unitsPerEm / source['head'].unitsPerEm
    have = base.getBestCmap()
    cmap = dict(have)
    order = base.getGlyphOrder()
    lost = []
    for c in sorted(set(wanted)):
        if ord(c) in cmap:
            continue
        if ord(c) not in names:
            lost.append(c)
            continue
        glyph, new = names[ord(c)], f'uni{ord(c):04X}'
        pen = TTGlyphPen(None)
        glyphs[glyph].draw(TransformPen(Cu2QuPen(pen, base['head'].unitsPerEm / 1000, reverse_direction=True), Transform(scale, 0, 0, scale)))
        drawn = pen.glyph()
        base['glyf'][new] = drawn          # (adds it to the glyphs' order)
        drawn.recalcBounds(base['glyf'])
        base['hmtx'][new] = (round(source['hmtx'][glyph][0] * scale), getattr(drawn, 'xMin', 0) or 0)
        cmap[ord(c)] = new
    if new_order := base['glyf'].glyphOrder:
        base.setGlyphOrder(list(new_order))
    for t in base['cmap'].tables:
        if t.isUnicode():
            t.cmap = {k: v for k, v in cmap.items() if t.format == 12 or k < 0x10000}
    base['maxp'].numGlyphs = len(base.getGlyphOrder())
    base['post'].formatType = 3.0
    table = base['name']
    table.names = []
    for i, text in {0: 'Made from ' + latin[:-4] + ' and ' + han[0][:-4] + ' (their copyrights: the licences beside this file)', 1: name, 2: 'Regular',
                    3: name, 4: name, 6: name.replace(' ', ''), 13: 'SIL Open Font License, Version 1.1', 14: 'https://openfontlicense.org'}.items():
        table.setName(text, i, 3, 1, 0x409)
    base.save(os.path.join(FONTS, out))
    size = os.path.getsize(os.path.join(FONTS, out))
    print(f'{out}: {len(cmap)} letters, {size:,} bytes' + (f'; neither font has {"".join(lost)}' if lost else ''))
    return set(map(chr, cmap))


def regions(letters):
    codes, out = sorted(map(ord, letters)), []
    for c in codes:
        if out and c == out[-1][1] + 1:
            out[-1][1] = c
        else:
            out.append([c, c])
    return out


def sprite_font(name, ttf, size, letters, what):
    lines = [f'<?xml version="1.0" encoding="utf-8"?>', f'<!-- {what} Written by tools/han_fonts.py. -->',
             '<XnaContent xmlns:Graphics="Microsoft.Xna.Framework.Content.Pipeline.Graphics">', '  <Asset Type="Graphics:FontDescription">',
             f'    <FontName>{ttf}</FontName>', f'    <Size>{size}</Size>', '    <Spacing>0</Spacing>', '    <UseKerning>true</UseKerning>',
             '    <Style>Regular</Style>', '    <DefaultCharacter>?</DefaultCharacter>', '    <CharacterRegions>']
    lines += [f'      <CharacterRegion><Start>&#{a};</Start><End>&#{b};</End></CharacterRegion>' for a, b in regions(letters)]
    lines += ['    </CharacterRegions>', '  </Asset>', '</XnaContent>', '']
    with open(os.path.join(FONTS, name + '.spritefont'), 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines))
    print(f'{name}.spritefont: {len(letters)} letters')


def main():
    said = translations()
    if not said:
        sys.exit('no language is written with Chinese characters')
    used = {c for t in said.values() for c in t if ord(c) > 0x7e}
    signs = set(SIGNS)
    text = merge('Inter.ttf', SANS, used | signs | common(), 'Triforge Han Text', 'HanText.ttf')
    title = merge('Fraunces.ttf', SERIF, used | signs, 'Triforge Han Title', 'HanTitle.ttf')
    sprite_font('HanText', 'HanText.ttf', 18, text, "The menus' text in a language written with Chinese characters.")
    sprite_font('HanTitle', 'HanTitle.ttf', 24, title, "The menus' titles in a language written with Chinese characters.")
    places = re.findall(r'\(\d+, \d+, "([^"]+)"\)', open(PLACES, encoding='utf-8').read())
    letters = {chr(c) for a, b in LATIN[:2] for c in range(a, b + 1)} | {c for p in places for c in said.get(p, '') if ord(c) > 0x7e}
    sprite_font('HanMapNames', 'HanTitle.ttf', 48, letters & title, "The world map's names in a language written with Chinese characters.")


if __name__ == '__main__':
    main()
