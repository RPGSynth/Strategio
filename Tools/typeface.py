"""Build the portable alpha-only glyph sheet. Dependencies: Pillow, fonttools, brotli.
Pass a directory containing the Fontsource DM Sans and DM Serif Display tgz files.
"""
import io, struct, sys, tarfile
from pathlib import Path
from PIL import Image, ImageFont, ImageDraw
from fontTools.ttLib import TTFont

base = Path(__file__).resolve().parents[1]
sheet = Image.new("L", (2048, 2048))
draw = ImageDraw.Draw(sheet)
data = bytearray()
x = y = h = 2
for family, weight, size in [('dm-sans',500,48), ('dm-sans',700,48), ('dm-serif-display',400,116)]:
    with tarfile.open(next(Path(sys.argv[1]).glob('fontsource-'+family+'-*.tgz'))) as package:
        raw = package.extractfile(f'package/files/{family}-latin-{weight}-normal.woff2')
        font = TTFont(io.BytesIO(raw.read()))
        (base / ('LICENSE-'+family+'.txt')).write_bytes(package.extractfile('package/LICENSE').read().replace(b' \n', b'\n'))
    buf = io.BytesIO()
    font.flavor = None
    font.save(buf)
    f = ImageFont.truetype(io.BytesIO(buf.getvalue()),size)
    data += struct.pack('<i', size)
    for code in range(32, 256):
        c = chr(code) if code not in range(127,160) else '?'
        left,top,right,bottom = f.getbbox(c, anchor='ls')
        w,hh = right-left+6,bottom-top+6
        if x+w+3 > sheet.width:
            x,y,h = 2,y+h+3,0
        assert y+hh < sheet.height
        draw.text((x+3-left,y+3-top),c,font=f,anchor="ls",fill=255)
        data += struct.pack('<6hf',x,y,w,hh,left-3,top-3,f.getlength(c))
        x += w+3
        h = max(h,hh)
(base/'Assets/Strategio/Resources/Type.bytes').write_bytes(data + sheet.tobytes())
