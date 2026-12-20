from io import BytesIO
from pathlib import Path
import struct
import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / 'AgentHub' / 'Orbit.frames'
scale = 3
width, height = 360 * scale, 500 * scale
vertical, horizontal = np.indices((height, width), dtype=np.float32)
horizontal = horizontal / scale - 180
vertical = vertical / scale - 250
random = np.random.default_rng(782)
with SOURCE.open('rb') as data:
    data.seek(20)
    offsets = struct.unpack('<400I', data.read(1600))

def frame(number):
    with SOURCE.open('rb') as data:
        data.seek(offsets[number])
        return Image.open(BytesIO(data.read(offsets[number+1]-offsets[number]))).convert('RGB')

def exposed(image, center_x, center_y, factor, floor):
    transform = (1 / (scale * factor),0,center_x-width / (2 * scale * factor),
                 0,1 / (scale * factor),center_y-height / (2 * scale * factor))
    bitmap = image.transform((width, height),Image.Transform.AFFINE,transform,Image.Resampling.BICUBIC)
    return np.maximum(0,np.array(bitmap,dtype=np.float32)-np.float32(floor))

def light(center_x,center_y,radius_x,radius_y):
    return np.exp(-((horizontal-center_x)/radius_x)**2-((vertical-center_y)/radius_y)**2)[:,:,None]

def screen(foreground,layer):
    return foreground+(255-foreground)*np.clip(layer,0,255)/255

def streak(center_x,center_y,length,tone):
    dx=horizontal-center_x
    dy=vertical-center_y
    glow=np.exp(-np.abs(dx)/length-np.abs(dy)*3.3)+np.exp(-np.abs(dx)*3.7-np.abs(dy)/length*.98)
    return glow[:,:,None]*np.float32(tone)+light(center_x,center_y,2.4,2.4)*np.float32(tone)*1.2

def render():
    layer=np.zeros((height,width,3),dtype=np.float32)+np.float32([5,7,13])
    layer+=light(-87,-75,166,185)*np.float32([8,16,29])
    layer+=light(92,65,149,161)*np.float32([19,13,13])
    layer+=light(0,0,95,101)*np.float32([5,6,8])
    layer+=light(-160,241,172,128)*np.float32([7,8,14])
    dust=random.random((height,width))**1100
    layer+=dust[:,:,None]*(random.random((height,width,1))**3)*np.float32([98,113,143])
    tails=exposed(frame(338),970,535,.465,(12,15,21))
    layer=screen(layer,tails*(1-light(0,0,180,172))*.37)
    path=exposed(frame(141),960,541,.351,(6,9,14))
    layer=screen(layer,path*1.36)
    mask=np.clip((92-vertical)/18,0,1)*np.clip((100-np.abs(horizontal))/17,0,1)*np.clip((99+vertical)/18,0,1)
    mark=exposed(frame(244),960,480,.372,(16,18,22))
    layer=screen(layer,mark*mask[:,:,None])
    layer+=streak(-106,-74,5.8,(109,149,202))
    layer+=streak(132,41,4.8,(190,142,95))
    layer+=streak(42,-175,2.9,(56,64,83))
    layer+=streak(-55,168,2.7,(63,76,95))
    layer+=random.normal(0,1.3,(height,width,1))
    final=Image.fromarray(np.uint8(np.clip(layer,0,255)))
    final.save(HERE/'Starlight.png',optimize=True)
    print(HERE/'Starlight.png')

if __name__=='__main__':
    render()
