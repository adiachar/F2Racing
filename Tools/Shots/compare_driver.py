"""Render matched game frames, then assemble a review pack without re-rendering."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
from PIL import Image, ImageDraw, ImageFont

FPS = 12
PARTS = ("walk", "breath", "gesture", "focus")
STILLS = {
    "portrait": "menu=driver",
    "crew": "pit=1 pits=1",
    "podium": "post=7,9.6,10.3,11.3,13.5 pos=1 postmode=short",
    "garage": "intro=8.6,11,14,18,21.8,23.6,25,27,29",
    "story": "story=welcome t=1,3,5",
    "home": "menu=home",
    "mode": "menu=mode",
}

def render(scene):
    if scene in PARTS:
        start = PARTS.index(scene)*18
        params = "intro=" + ",".join(f"{18.5+i/FPS:.3f}" for i in range(start,start+18))
        w,h = 896,504
    else:
        params = STILLS[scene]
        w,h = 1600,900
    subprocess.run([sys.executable, str(Path(__file__).with_name("shoot.py")), "--build","web",
        "--out","frames","--track","Monza","--cam","chase","--s","300","--cars","12",
        "--quality","High","--w",str(w),"--h",str(h),"--strict","--settle","0.3",
        "--warm","2","--param",*params.split()],check=True)

def pairs(scene):
    def files(side):
        return {p.name:p for p in Path(f"pairs/frames-{side}-{scene}").glob("shot_*.png")}
    a,b = files("reference"),files("WebGL")
    if not a or a.keys()!=b.keys() or (scene in PARTS and len(a)!=18):
        raise ValueError(f"Missing or unmatched frames in {scene}: {len(a)}, {len(b)}")
    for name in sorted(a):
        left,right = Image.open(a[name]).convert("RGB"),Image.open(b[name]).convert("RGB")
        if left.size!=right.size:
            raise ValueError(name)
        yield name,left,right

def board(left,right,label):
    w,h=left.size
    bar=56 if w<1000 else 82
    im=Image.new("RGB",(2*w,h+bar),"#0d1119")
    pen=ImageDraw.Draw(im)
    font=ImageFont.truetype("DejaVuSans-Bold.ttf",bar//3)
    for x,title,pic,color in [(0,"MAIN   /   29623a6",left,"#cbd3df"),
                            (w,"DRIVER   /   "+os.environ.get("GITHUB_SHA","trial")[:7],right,"#67efcd")]:
        im.paste(pic,(x,bar))
        pen.rectangle((x,bar-4,x+w-1,bar-1),color)
        pen.text((x+24,bar//2-1),title,font=font,anchor="lm",fill=color)
        pen.text((x+w-24,bar//2-1),label,font=font,anchor="rm",fill="white")
    return im

def compare():
    out=Path("review")
    out.mkdir(exist_ok=True)
    for scene in STILLS:
        for name,a,b in pairs(scene):
            label=scene.upper()
            if scene in ("garage","story","podium"):
                label+="   /   "+name.split("_")[2][1:]+" s"
            board(a,b,label).save(out/(scene+"-"+name[5:-4]+".jpg"),quality=95,subsampling=0)
    temp=Path("movie")
    temp.mkdir(exist_ok=True)
    for i,scene in enumerate(PARTS):
        for k,(name,a,b) in enumerate(pairs(scene)):
            frame=18*i+k
            board(a,b,f"PRE-RACE   /   {18.5+frame/FPS:.2f} s").save(temp/f"{frame:03}.png")
    ffmpeg=shutil.which("ffmpeg")
    if not ffmpeg:
        import imageio_ffmpeg
        ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
    subprocess.run([ffmpeg,"-y","-loglevel","error","-framerate",str(FPS),"-i","movie/%03d.png",
        "-frames:v","72","-pix_fmt","yuv420p","-c:v","libx264","-crf","15","-movflags","+faststart",
        str(out/"01-Pre-race.mp4")],check=True)

if __name__=="__main__":
    if sys.argv[1]=="render":
        render(sys.argv[2])
    else:
        compare()
