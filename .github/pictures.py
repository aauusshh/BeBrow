import base64, io, sys
from pathlib import Path
from PIL import Image
for f in sorted(Path(sys.argv[1]).glob("*.*")):
    if f.suffix.lower() in (".png", ".bmp", ".jpg"):
        o = io.BytesIO(); i = Image.open(f).convert("RGB")
        if f.stem in ("front-beside", "front-reading", "front-costs-light", "front-costs-dark", "front-side-dark", "front-settings-light"):
            i.quantize(256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).save(o, "PNG", optimize=True)
        elif f.stem.startswith(("day-","keyboard","several")):
            i.thumbnail((900, 700)); i.save(o, "JPEG", quality=50)
        else: continue
        print("PICTURE", f.stem, base64.b64encode(o.getvalue()).decode())
