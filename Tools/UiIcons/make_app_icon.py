from PIL import Image, ImageDraw, ImageFont
import sys
S=1024
img=Image.new("RGB",(S,S))
top=(234,32,46); bot=(120,10,22)
px=img.load()
for y in range(S):
    t=y/(S-1); c=tuple(int(top[i]*(1-t)+bot[i]*t) for i in range(3))
    for x in range(S): px[x,y]=c
d=ImageDraw.Draw(img)
F="/usr/share/fonts/opentype/inter/Inter-BlackItalic.otf"
def line(txt,size,cy,col):
    f=ImageFont.truetype(F,size); b=d.textbbox((0,0),txt,font=f)
    w=b[2]-b[0]; h=b[3]-b[1]
    d.text(((S-w)/2-b[0],cy-h/2-b[1]),txt,font=f,fill=col)
line("REAL",168,236,(255,255,255))
line("GRID",318,468,(255,255,255))
line("GP",268,752,(20,20,22))
img.save(sys.argv[1])
