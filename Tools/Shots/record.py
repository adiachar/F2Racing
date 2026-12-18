import base64,os,shutil,sys,subprocess,time,urllib.parse
from pathlib import Path
from PIL import Image
from playwright.sync_api import sync_playwright
import shoot,imageio_ffmpeg
name=sys.argv[1]
out=Path("out")
out.mkdir(exist_ok=True)
frames=Path('frames')
frames.mkdir(exist_ok=True)
tow=dict(s=300,rv='-18:0:0',pace=.90,count=151)
dive=dict(s=440,rv='-14:0:0',plat=1.5,pace=.90,count=146,tod='evening')
snap=dict(s=2120,cars=0,pace=.96,ev='1.4:1.65:g:1',ck=.45,count=98,pre=4)
flick=dict(s=2860,cars=0,pace=.96,ev='2.2:2.45:g:1',ck=.45,count=112,pre=4,tod='morning')
options={
 'tow':tow,'tail':dict(tow,fly='0.42,1.3,-1.4',at='0,0.64,-9',fov=46,count=75),
 'visor':dict(tow,cam='cockpit'),
 'dive':dive,'bend':dict(dive,fly='1.6,6,-7',at='1,0,2',fov=48),
 'kerb':dict(dive,kcam='829,-12,2.5',fov=28),
 'snap':dict(snap,cam='cockpit'),'slide':snap,
 'flick':dict(flick,cam='cockpit'),'catch':flick,
 'box':dict(service=1,cars=8,fly='4.6,1.7,5.4',at='0,.65,.5',fov=43,count=57,pre=0),
 'pack':dict(s=120,rv='-14:0:0;14:-2:0;28:1:0;44:0:0;-28:1:0',cars=5,pace=.94,count=137),
 'pitentry':dict(cycle=1,cam='far',count=108,pre=0),
 'pitexit':dict(cycle=3,fly='-1.0,4.3,-7.4',at='-1.3,.3,4',fov=54,count=144,pre=0),
 'pitdash':dict(cycle=3,cam='halo',count=144,pre=0),
 'pitstop':dict(cycle=2,fly='3.9,2.5,5.6',at='0,.55,0',fov=46,count=94,pre=0),
 'test':dict(tow,count=8,pre=2,w=640,h=360)}
options.update(apex=dict(snap,ck=.85,ev="1.4:1.60:g:1",count=114,cam="cockpit"),exitcam=dict(snap,ck=.85,ev="1.4:1.60:g:1",count=114,cam="chase"),hands=dict(snap,s=3890,ck=.55,ev="2.2:2.45:g:1",count=108,cam="cockpit"),front=dict(options["pack"],fly="2.3,1.1,6.35",at="0,.5,0",fov=41,count=88),mirror=dict(options["pack"],fly="0.65,1.26,-1.8",at="0,.63,-9",fov=39,count=118))
options.update(crew=dict(cycle=2,seed=24,cam="chase",count=89,pre=0),service=dict(cycle=2,seed=24,fly="-3.6,1.68,4.95",at="0,.6,.15",fov=48,count=89,pre=0),boxcall=dict(cycle=1,seed=24,fly="1.2,2.5,2.3",at="2,.5,-10",fov=45,count=111,pre=0),pitpass=dict(cycle=3,seed=24,fly="-1.25,1.48,.45",at="-6,.8,-9",fov=55,count=90,pre=0))
opts=options[name]
q=dict(shot=1,store='yes',cam='chase',s=100,w=1280,h=720,track='Monza',quality='High',cars=1,pace=.93,plat=0,rv='-16:0:0',count=160,pre=12,fps=24,settle=0,warm=1,tod='afternoon',weather='dry',tcoff=1)
q.update(opts)
q.update(dict(t.split('=',1) for t in sys.argv[2:]))
n=int(q['count'])
server=shoot.serve(shoot.find_index(os.path.abspath("web")),0,False)
url="http://127.0.0.1:%d/index.html?"%server.server_address[1]+urllib.parse.urlencode(q,safe=",:;")
print(url,flush=True)
start=time.monotonic()
shots=set()
data={}
waves={}
def frame(i,src):
 (frames/('%04d.jpg'%i)).write_bytes(base64.b64decode(src.split(',')[1]))
 shots.add(i)
 if i%12==0: print(i,int(time.monotonic()-start),len(data),len(waves),flush=True)
def log(msg):
 s=msg.text.strip()
 if s.startswith('DATA '): data[int(s.split()[1])]=s.splitlines()[0]
 elif s.startswith('WAVE '): return
 elif s.startswith(('CYCLE ','CHOSEN ')):
  with (out/(name+'.log')).open('a') as file: print(s.splitlines()[0],file=file)
  print(s.splitlines()[0],flush=True)
 elif 'Exception' in s or (msg.type=='error' and 'Collider' not in s):print(s[:240],flush=True)
with sync_playwright() as p:
 b=p.chromium.launch(executable_path=shutil.which("google-chrome") or shutil.which("chromium"),args=shoot.CHROME_ARGS)
 page=b.new_page(viewport={'width':int(q['w']),'height':int(q['h'])})
 page.add_init_script(shoot.INIT_JS%(int(q['w']),int(q['h']))+"""
 const gc=HTMLCanvasElement.prototype.getContext;
 HTMLCanvasElement.prototype.getContext=function(t,o,...rest){
 if(t.includes('webgl'))o={...o,preserveDrawingBuffer:true};
 return gc.call(this,t,o,...rest)};
 """)
 page.on('console',log)
 page.on('pageerror',lambda e:print(str(e)[:300],flush=True))
 page.expose_function('recordFrame',frame)
 page.goto(url,wait_until='domcontentloaded')
 while len(shots)<n and time.monotonic()-start<(1800 if shots else 540):
  page.wait_for_timeout(500)
  if page.title().startswith("SHOT_ERROR"):break
 page.wait_for_timeout(400)
 print(page.title(),len(shots),len(data),len(waves),flush=True)
 b.close()
(out/(name+'.txt')).write_text('\n'.join(data[k] for k in sorted(data)))
if not shots:raise RuntimeError('no frames')
sheet=Image.new('RGB',(4*320,((len(shots)+31)//32)*180))
for j,i in enumerate(sorted(shots)[::8]):
 sheet.paste(Image.open(frames/('%04d.jpg'%i)).resize((320,180)),(j%4*320,j//4*180))
sheet.save(out/(name+'.jpg'),quality=90)
audio=[]
if len(waves)==n:
 Path('wave.raw').write_bytes(b''.join(waves[i] for i in range(n)))
 audio=['-f','f32le','-ar',data[0].split()[3],'-ac','2','-i','wave.raw','-c:a','aac','-b:a','192k']
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),'-y','-loglevel','error','-framerate',str(q['fps']),'-i','frames/%04d.jpg',*audio,'-pix_fmt','yuv420p','-vcodec','libx264','-preset','fast','-crf','14',str(out/(name+'.mp4'))],check=True)
assert len(shots)==n
