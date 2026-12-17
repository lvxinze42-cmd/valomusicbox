from pathlib import Path
from PIL import Image, ImageDraw
im=Image.new("RGBA",(256,256))
d=ImageDraw.Draw(im)
d.rounded_rectangle((2,2,253,253),65,fill='#FF6C74')
for i,h in enumerate([41,95,149,82,32]):
 x=52+i*38
 c='#23161c'
 d.rounded_rectangle((x-11,118-h//2,x+11,138+h//2),radius=11,fill=c)
im.save(Path(__file__).resolve().parents[1]/'assets'/'mark.ico',sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
