"""Generate the fixed-weight TMP font and the ligature lookup from Noto Emoji."""

import argparse
import json
from pathlib import Path

from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont


def build(source: Path, destination: Path) -> None:
    font = instantiateVariableFont(TTFont(source, recalcTimestamp=False), {'wght': 400}, static=True)
    names = {1: 'Vector Emoji', 2: 'Regular', 3: 'VectorEmoji-Regular', 4: 'Vector Emoji Regular',
             6: 'VectorEmoji-Regular', 16: 'Vector Emoji', 17: 'Regular'}
    for record in font['name'].names:
        if record.nameID in names:
            record.string = names[record.nameID].encode(record.getEncoding())

    cmap = font.getBestCmap()
    codepoints = {glyph: value for value, glyph in reversed(sorted(cmap.items()))}
    sequences = {}
    for lookup in font['GSUB'].table.LookupList.Lookup:
        for subtable in lookup.SubTable:
            for first, ligatures in getattr(subtable, 'ligatures', {}).items():
                for ligature in ligatures:
                    glyphs = [first, *ligature.Component]
                    if all(glyph in codepoints for glyph in glyphs):
                        sequence = ''.join(chr(codepoints[glyph]) for glyph in glyphs)
                        sequences.setdefault(sequence.replace('\ufe0f', ''), ligature.LigGlyph)

    # TextMesh Pro 3.0 uses the character map without applying the font's GSUB ligatures.
    # The supplementary private-use area makes the existing combined glyphs addressable.
    mapping = {}
    for index, (sequence, glyph) in enumerate(sorted(sequences.items()), start=0xF0000):
        if index > 0xFFFFD:
            raise ValueError('Emoji codepoints exceed the supplementary private-use area.')
        for table in font['cmap'].tables:
            if table.isUnicode() and table.format == 12:
                table.cmap[index] = glyph
        mapping[sequence] = chr(index)
    del font['GSUB']
    font.save(destination / 'VectorEmoji.ttf')
    (destination / 'VectorEmojiSequences.json').write_text(
        json.dumps(mapping, ensure_ascii=True, separators=(',', ':')) + '\n', encoding='utf-8')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('destination', type=Path)
    args = parser.parse_args()
    build(args.source, args.destination)
