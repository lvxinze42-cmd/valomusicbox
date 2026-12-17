# Original local countdown cues, composed from oscillators, noise and Windows TTS.
from pathlib import Path
import sys, wave
import numpy as np
base=Path(sys.argv[1])
root=Path(sys.argv[2])/'倒计时'
root.mkdir(exist_ok=True)
fs=44100
rng=np.random.default_rng(4637)
pi2=np.pi*2
def grid(sec):
    return np.arange(int(fs*sec))/fs
def env(t,attack,release):
    return np.minimum(1,t/attack)*np.minimum(1,(t[-1]-t)/release)
def filterwave(x,lo,hi):
    f=np.fft.rfftfreq(len(x),1/fs)
    spec=np.fft.rfft(x)
    mask=(1/(1+(lo/(f+.01))**6))*(1/(1+(f/hi)**8))
    return np.fft.irfft(spec*mask,len(x))
def rms(x):
    return np.sqrt(np.mean(x*x))
def speak(which,n,speed,radio):
    path=base/'speech'/(which+str(n)+'.wav')
    if not path.is_file():
        # No matching Windows voice. Keep the synthesised cue usable.
        return np.zeros(int(fs*.42))
    with wave.open(str(path)) as w:
        a=np.frombuffer(w.readframes(w.getnframes()),'i2').astype(float)/32768
        sr=w.getframerate()
    z=np.flatnonzero(abs(a)>.0022)
    if not len(z):
        return np.zeros(int(fs*.42))
    a=a[max(z[0]-650,0):z[-1]+1450]
    x=np.interp(np.arange(0,len(a)-1,speed*sr/fs),np.arange(len(a)),a)
    x=filterwave(x,170 if radio else 85,4100 if radio else 7100)
    x=x/rms(x)
    x=np.tanh(x*(.44 if radio else .32))
    x=(x+.35*filterwave(x,1200,3300))
    x=x/rms(x)
    return x*env(np.arange(len(x))/fs,.008,.035)
def synth(i,voice,speed,rootHz,panic):
    left=np.zeros(fs*10);right=left.copy()
    def add(s,a,gain=1,pan=0):
        start=int(s*fs)
        if start>=len(left):return
        x=a[:len(left)-start]*gain
        left[start:start+len(x)]+=x*(1-pan)
        right[start:start+len(x)]+=x*(1+pan)
    t=grid(10)
    fx=np.sin(pi2*(rootHz*t+.16*np.sin(pi2*.34*t)))
    stab=np.sin(pi2*(rootHz*1.06*t+.07*np.sin(pi2*.24*t)))
    pulse=(.44+.56*np.cos(pi2*(.5*t+.038*t*t)))**2
    bed=(fx+.67*stab+.6*np.sin(pi2*(rootHz*2.006*t+.1*np.sin(pi2*.7*t))))*(.3+.5*pulse)*(.9+t/20)
    add(0,bed*env(t,.14,.42),.063)
    white=rng.normal(size=len(t))
    hiss=filterwave(white,380,1800)
    add(0,hiss*env(t,.6,.45)*(.3+t/10),.055)
    if i in (0,1,3):
        # distant warning siren with slowly increasing pitch and cycle rate
        rate=.50*t+.018*t*t
        freq=rootHz*(5.15+1.4*(1-np.cos(pi2*rate)))+8*t
        az=pi2*np.cumsum(freq)/fs
        siren=(np.sin(az)+.21*np.sin(az*2.007)+.12*np.sin(az*3))*env(t,.24,.58)*(.25+.75*np.sin(pi2*(rate-.12))**2)
        add(0,siren,.052*panic,-.28);add(.13,siren,.036*panic,.28)
    for j in range(10):
        n=10-j
        power=.7+j*.045
        u=grid(.48)
        heart=np.sin(pi2*(rootHz*u+2.2*(1-np.exp(-u*36))))+.34*np.sin(pi2*rootHz*2*u)
        heart*=np.exp(-u*9)*env(u,.002,.05)
        add(j,heart,.30*power);add(j+.235,heart,.14*power)
        if j>=7:add(j+.55,heart,.15*power)
        for k in range(1 if n>3 else 2):
            u=grid(.122 if n>3 else .094)
            hz=(rootHz*11 if n>3 else rootHz*14)*[1,.95,1.3,.9,1.18][i]
            beep=(np.sin(pi2*hz*u)+.26*np.sin(pi2*hz*2.003*u))*env(u,.006,.032)
            add(j+.003+.5*k,beep,.067*power)
            tick=filterwave(rng.normal(size=len(u)),700,8700)*np.exp(-u*75)
            add(j+.5*k,tick,.17*power,(-1)**j*.26)
        if i in (2,4):
            u=grid(.35)
            hz=rootHz*[4,6,8,8.5][(j+i)%4]
            add(j+.5,np.sin(pi2*hz*u)*np.exp(-u*11)*env(u,.005,.08),.079,.2*(-1)**j)
        x=speak(voice,n,speed*(.99 if n<=3 else 1),i in (0,1,2,3))
        onset=j+.046
        add(onset,x,.216 if n>3 else .236)
        for dt,amp,pan in [(.051,.026,.65),(.09,.019,-.65),(.148,.012,.16),(.225,.009,-.28)]:
            add(onset+dt,x,amp,pan)
    u=grid(.43)
    add(9.57,(np.sin(pi2*(rootHz*5*u+450*u*u))*.066+filterwave(rng.normal(size=len(u)),320,3800)*.155)*env(u,.34,.085))
    data=np.tanh(np.column_stack([left,right])*1.28)
    data*=env(t,.005,.065)[:,None]
    data*=min(.155/rms(data),.93/np.max(abs(data)))
    raw=np.rint(data*32767).astype('<i2')
    with wave.open(str(root/('%02d.wav'%i)),'wb') as out:
        out.setparams((2,2,fs,0,'NONE','not compressed'))
        out.writeframes(raw.tobytes())
    print(i,voice,round(rms(data),3),round(np.max(abs(data)),3),len(raw)/fs,'s')
for i,v in enumerate([('male',.865,73.42,1),('zh',.84,65.41,.96),('female',.95,82.41,.8),('male',.775,55,1.45),('zh',.97,98,.65)]):synth(i,*v)
