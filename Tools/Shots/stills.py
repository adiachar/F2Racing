import os,sys,subprocess,shutil
from pathlib import Path
name=sys.argv[1]
scenes={
'hero':['Monza afternoon dry 100,300,460,3200 chase three=1 fly=2.6,1.08,6.1 at=-.25,.58,0 fov=37 kmh=242','Monza morning dry 50,1300,3210 chase three=1 fly=-3.1,1.6,6.75 at=.65,.5,0 fov=40 kmh=165'],
'cockpit':['Monza afternoon dry 180,295,2620,4411 cockpit,halo side=3 kmh=234 halocockpit=0','Monza evening dry 2910,3210,5080 chase,cockpit kmh=214'],
'wet':['Spa afternoon wet 100,640,1800,3010 chase,cockpit,far kmh=178 tyres=4','Monza evening damp 320,1230,3200 chase kmh=200 tyres=3'],
'packshot':['Monza afternoon dry 120,340,580,2620 far,chase,tv three=1 kmh=270','Spa morning dry 60,560,1210,4220 chase,halo kmh=224'],
'pitlane':['Monza afternoon dry 300 chase pit=1 pits=1','Monza afternoon dry 300 chase pit=1 pits=.9 fly=4.8,2.75,5 at=0,.7,.2 fov=49','Monza afternoon dry 300 chase intro=5.84,7.3,9.6,12.2,18,20.5,23.6,25,27,29'],
'drive':['Monza afternoon dry 60,300,1440,2110 chase,cockpit hud=1 kmh=242','Spa afternoon dry 300,680,2150,4000,5030 chase,far kmh=203 side=-3']}
for j,s in enumerate(scenes[name]):
 t,tod,wx,spots,cams,*params=s.split()
 folder=Path('out')/(name+str(j))
 subprocess.run([sys.executable,os.path.join(os.path.dirname(__file__),'shoot.py'),'--build','web','--out',str(folder),'--w','1920','--h','1080','--cars','12','--track',t,'--quality','Ultra','--tod',tod,'--weather',wx,'--s',spots,'--cam',cams,'--settle','1','--warm','2','--param',*params],check=True)
