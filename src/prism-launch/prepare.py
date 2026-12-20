from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ASSETS = HERE / "assets"
ASSETS.mkdir(exist_ok=True)
SCALE = 5
MARK_W = 252
WORD_W = 245
FRAME_W = 460
FRAME_H = 408
LOGO_CENTER = -47
WORD_CENTER = 123
WIDTH = 1920
HEIGHT = 1080

def word_mask():
    family = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", size=82*SCALE)
    tracking = 3.7*SCALE
    letters = "agentHub"
    layer = Image.new("L", (600*SCALE,140*SCALE), 0)
    brush = ImageDraw.Draw(layer)
    for index, letter in enumerate(letters):
        start = 8*SCALE + family.getlength(letters[:index+1]) - family.getlength(letter) + tracking*index
        brush.text((start,0),letter,font=family,fill=255)
    tight = layer.crop(layer.getbbox())
    return tight.resize((WORD_W*SCALE,round(tight.height*WORD_W*SCALE/tight.width)),Image.Resampling.LANCZOS)

def make_assets():
    mark = Image.open(ROOT/"assets"/"agentHub-白色.png").getchannel('A')
    case = mark.point(lambda value: 255 if value>127 else 0).getbbox()
    mark = mark.crop(case)
    emblem = mark.resize((MARK_W*SCALE,round(mark.height*MARK_W*SCALE/mark.width)),Image.Resampling.LANCZOS)
    word = word_mask()
    full = Image.new("L", (FRAME_W*SCALE,FRAME_H*SCALE))
    for image,center in [(emblem,LOGO_CENTER),(word,WORD_CENTER)]:
        full.paste(image,((full.width-image.width)//2,(full.height-image.height)//2+center*SCALE))
    full = full.resize((FRAME_W*3, FRAME_H*3),Image.Resampling.LANCZOS)
    full.save(ASSETS/"mask.png")
    (ASSETS/"shape.bin").write_bytes(full.tobytes())
    page = Image.open(ROOT/"docs"/"images"/"main.png")
    plate = Image.new("RGB",page.size,(21,22,24))
    plate.paste(page.convert("RGBA"),(0,0),page.convert("RGBA").getchannel("A"))
    plate = plate.resize((WIDTH,HEIGHT),Image.Resampling.LANCZOS)
    for radius in (0,2,6,14,30):
        image = plate.filter(ImageFilter.GaussianBlur(radius)) if radius>0 else plate
        (ASSETS/f'home{radius}.bin').write_bytes(image.tobytes())
    plate.save(ASSETS/'home.png')
    print("Emblem",emblem.size,"type",word.size,"plate",plate.size)

if __name__=="__main__":
    make_assets()
