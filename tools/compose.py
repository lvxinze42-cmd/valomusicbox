"""Compose the local music pack from oscillators and seeded percussion."""
import numpy as np, sys, wave
from pathlib import Path
out=Path(sys.argv[1])
folder=out/'曲库'
folder.mkdir(exist_ok=True)
sr=44100
pi=np.pi
rng=np.random.default_rng(8703)
def add(sec,y,gain,pan=0,fx=True):
    at=round(sec*sr)
    if at>=len(mix):return
    n=min(len(y),len(mix)-at)
    buf=y[:n]*gain
    pan=np.sqrt([1-pan,1+pan])
    mix[at:at+n]+=buf[:,None]*pan
    if fx:send[at:at+n]+=buf[:,None]*pan
def sin(x):return np.sin(2*pi*x)
def ramp(t,att,rel):
    return np.minimum(1,t/att)*np.minimum(1,np.maximum(0,(t[-1]-t)/rel))
def n(beat,note,length,gain=.25,voice='key',pan=0,slide=0):
    t=np.arange(max(10,int(sr*B*length)))/sr
    f=440*2**((note-69)/12)
    p=f*t
    if slide:p=f*t*(1+slide*.5*t/t[-1])
    if voice=='key':
        y=(sin(p+.072*sin(p*3)*np.exp(-t*14))+.29*sin(p*2.006)*np.exp(-6*t)+.14*sin(p*4.01)*np.exp(-12*t)+.055*sin(p*6.98)*np.exp(-20*t))
        y*=ramp(t,.003,.12)*np.exp(-t*3.8)
    elif voice=='glass':
        y=(sin(p)+.22*sin(p*3.002)*np.exp(-t*4)+.24*sin(p*2.005)*np.exp(-t*5)+.13*sin(p*5.98)*np.exp(-t*10))*ramp(t,.002,.2)*np.exp(-t*2.65)
    elif voice=='bass':
        y=(sin(p)+.28*sin(p*2)+.15*sin(p*3)+.08*sin(p*5))*ramp(t,.011,.062)*np.exp(-t*.62)
    elif voice=='lead':
        y=sum((sin(p*k+.002*sin(5*t))+.46*sin(p*k*1.004)+.46*sin(p*k*.996))*(.5/k**1.4) for k in range(1,8))
        y*=ramp(t,.007,.07)*np.exp(-1.3*t)
    else:
        y=(.47*sin(p*1.003)+.47*sin(p*.997)+.22*sin(p*2)+.12*sin(p*3.008)+.1*sin(p*4))*ramp(t,.12,.28)
        y*=.8-.22*np.cos(2*pi*t/B)
    add(beat*B,y,gain,pan,voice!='bass')
def drum(beat,kind,amp=1):
    t=np.arange(int(sr*.52))/sr
    a=rng.standard_normal(len(t))
    high=np.diff(a,prepend=0)
    if kind=='kick':
        y=sin(49*t+2.05*(1-np.exp(-t*39)))*np.exp(-t*11)+.07*high*np.exp(-t*330)
        add(beat*B,y*ramp(t,.0006,.1),.68*amp,0,False)
    if kind=='snap':
        y=np.convolve(a,[.2,.45,.25,.1],'same')
        y=(.85*y+.12*high)*np.exp(-t*22) +.36*sin(t*191)*np.exp(-t*34)
        add(beat*B,y*ramp(t,.001,.1),.47*amp,-.08)
        add(beat*B+.016,y*ramp(t,.001,.1),.21*amp,.18)
    if kind=='hat':
        y=high*np.exp(-t*64)*ramp(t,.0009,.07)
        add(beat*B,y,.059*amp,.35*(1 if beat%1 else -1),False)
    if kind=='air':
        y=np.convolve(a,np.ones(12)/12,'same')*ramp(t,.37,.14)
        add(beat*B,y,.21*amp,.12)
def begin(length,bpm):
    global mix,send,B
    B=60/bpm
    mix=np.zeros((round(length*sr),2))
    send=np.zeros_like(mix)
def finish():
    y=mix.copy()
    for i in range(1,5):
        d=round(B*sr*.75*i)
        if d<len(y):y[d:]+=send[:-d,::(-1 if i%2 else 1)]*(.215**i)
    for i in range(15):
        d=round((.035+i*.014+rng.uniform(-.006,.006))*sr)
        y[d:]+=send[:-d,::(-1 if i%2 else 1)]*(.051*.89**i)
    y*=np.minimum(1,np.arange(len(y))[::-1]/(sr*.27))[:,None]
    y=np.tanh(y*.99)
    y=y*min(.90/max(abs(y).max(),.01),.137/np.sqrt((y*y).mean()))
    return y.astype(np.float32)
def write(p,y):
    with wave.open(str(p),'wb') as w:
        w.setparams((2,2,sr,0,'NONE',''))
        w.writeframes(np.round(np.clip(y,-1,1)*32765).astype('<i2').tobytes())
    print(p.name,round(len(y)/sr,2),round(np.abs(y).max(),3),round(np.mean(y**2)**.5,3))
tracks=[]
for j in range(5):
    seq=[[76,83,88],[78,81,86,90],[79,83,86,90,95],[81,85,88,90,93,97],[83,86,90,95,97,95]][j]
    begin([1.32,1.66,2.18,2.8,5.5][j],144)
    base=[40,38,43,45,40][j]
    drum(0,'kick',.76)
    n(0,base,1.12,.39,'bass')
    for i,note in enumerate(seq):
        n(.235*i,note,1.55,.305 if note<90 else .235,'glass',(-1)**i*.24)
        if j>=1:n(.235*i+.012,note-12,.7,.16,'lead')
    for note in [base+24,base+31,base+38]:n(.01,note,2.4,.115,'pad',rng.uniform(-.6,.6))
    if j>=2:
        drum(1,'snap',.68); drum(1.5,'kick',.8)
        n(1.5,base+12,1.1,.34,'bass')
        n(1.5,seq[-1]-12,1.6,.32,'lead')
        for k in range(4):drum(.5*k,'hat',.9)
    if j>=3:
        drum(2,'kick');drum(3,'snap',.75)
        for k,note in enumerate(([85,88,90,97] if j==3 else [90,86,83,90])): n(2+k*.32,note,1.2,.21,'key',.26*(-1)**k)
        n(2,base,2,.34,'bass')
    if j==4:
        for k,root in enumerate([36,38,40]):
            at=4+2*k
            drum(at,'kick');drum(at+1,'snap',.74)
            n(at,root,2.0,.46,'bass')
            for a in range(4):
                drum(at+a*.5,'hat')
                n(at+a*.5,[76,79,83,86,81,78,74,81,83,86,88,95][k*4+a],1.36,.29,'lead',.2*(-1)**a)
            for iv in [12,19,28 if k<2 else 27]:n(at,root+iv,2.6,.14,'pad')
        n(10,88,2,.27,'glass');drum(10,'kick',.8)
    tracks.append(finish())
begin(2.6,118)
for k,note in enumerate([76,71,67,63,52]):
    start=[0,.32,.66,1.08,1.72][k]
    n(start,note,[.39,.42,.55,.7,1.96][k],.29,'lead',-.17+k*.09,-.11 if k!=4 else -.42)
    n(start,note-12,.88,.19,'key')
drum(1.72,'kick',.67)
n(1.72,35,1.6,.33,'bass',0,-.26)
tracks.append(finish())
chords={
 'E':(40,[59,64,67,71,78]),'C':(36,[55,60,64,71,74]),'G':(43,[55,59,62,69,74]),'D':(38,[57,62,66,69,76]),
 'A':(33,[57,60,64,71,76]),'B':(35,[54,59,63,69,75])}
def theme(seq,bpm,drive,melody,close):
    begin((4*len(seq)+3)*60/bpm,bpm)
    for k,letter in enumerate(seq+close):
        root,tones=chords[letter];t=k*4
        for i,note in enumerate(tones):
            n(t,note,4.33,.10 if drive else .114,'pad',-.70+i*.32)
            n(t+i*.043,note,2.52,.132,'key',.25*(-1)**i)
        n(t,root,1.55,.33,'bass')
        if k==len(seq):
            n(t,tones[1]+12,2.55,.33,'glass');drum(t,'kick',.66);break
        n(t+1.56,root+12,.43,.19,'bass')
        n(t+2,root,1.87,.34,'bass')
        if drive:
            for beat in (0,1.5,2.5):drum(t+beat,'kick',.88 if beat==0 else .65)
            for beat in (1,3):drum(t+beat,'snap',.73)
            for i in range(8):drum(t+i*.5,'hat',.6+.29*(i%2))
        for i,ind in enumerate([0,2,3,1,0,3,2,4]):
            n(t+.5*i,tones[ind],1.36,.107 if drive else .158,'key',.37*(-1)**i)
        for beat,note in melody[k%len(melody)]:
            n(t+beat,note,1.12,.21 if drive else .165,'lead' if drive else 'glass',.09)
        if drive and k%2==1:drum(t+2.9,'air',.67)
    tracks.append(finish())
up=[[(0,83),(.75,79),(1.5,81),(2,83),(3,86)],[(0,90),(.75,86),(1.5,81),(2.5,78),(3,81)],[(0,79),(.5,76),(1,79),(2,83),(3.5,81)],[(0,79),(1,78),(2,74),(3,78),(3.5,81)]]
down=[[(0,83),(1,79),(2.5,76)],[(0,78),(1,74),(2,71)],[(0,76),(1.5,72),(3,71)],[(0,69),(1,71),(2,75)]]
theme('ECGD',112,False,[[(1,83),(2.5,79)],[(1,76),(3,74)],[(1,79),(1.75,83),(2.5,86)],[(1,81),(2.5,78)]],'E')
theme('GD',138,True,up,'G')
theme('EB',109,False,down,'E')
theme('GDEC'+'GDEC',132,True,up[:2]+[[(0,88),(.75,86),(1.5,83),(2.5,79),(3,76)],[(0,79),(.5,81),(1,83),(2,86),(3.5,90)]],'G')
theme('EDCB'+'EACB',96,False,down,'E')
theme('ACGD',106,False,[[(0,81),(1.5,76),(3,79)],[(0,83),(2,79),(3,76)]],'E')
for k,y in enumerate(tracks):write(folder/('%02d.wav'%k),y)
