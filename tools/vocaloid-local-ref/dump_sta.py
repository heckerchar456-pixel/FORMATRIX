#!/usr/bin/env python3
"""Dump STA (stationary vowel) units and Sil diphones of a VOCALOID2-4 bank into one small zip.
Usage: python3 dump_sta.py CV_MIKU.ddi CV_MIKU.ddb out.zip"""
import sys, os, io, wave, zipfile, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bank import Bank
def wav(x):
    b=io.BytesIO(); w=wave.open(b,'wb'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100)
    w.writeframes((np.clip(x,-1,1)*32767).astype('<i2').tobytes()); w.close(); return b.getvalue()
bk=Bank(sys.argv[1],sys.argv[2]); f=open(sys.argv[2],'rb')
sil=bk.ids.get('Sil'); rep=[]
z=zipfile.ZipFile(sys.argv[3],'w',zipfile.ZIP_DEFLATED)
n=0
for pid,us in sorted(bk.sta.items()):
    for k,u in enumerate(us):
        a=bk.audio(u,f)
        if a is None: rep.append('STA %s #%d unresolved'%(bk.names.get(pid),k)); continue
        z.writestr('sta/%s_%d.wav'%(bk.names.get(pid,pid).replace('\\','Y').replace("'",'p'),k),wav(a)); n+=1
        rep.append('STA %s #%d dur=%.3fs frames=%d samples=%d rms=%.3f'%(bk.names.get(pid),k,u.dur,u.frames,len(a),float(np.sqrt((a**2).mean()))))
m=0
for (l,r),us in sorted(bk.art.items()):
    if sil in (l,r):
        for k,u in enumerate(us[:2]):
            a=bk.audio(u,f)
            if a is None: continue
            z.writestr('sil/%s_%s_%d.wav'%(bk.names.get(l,l).replace('\\','Y').replace("'",'p'),bk.names.get(r,r).replace('\\','Y').replace("'",'p'),k),wav(a)); m+=1
            if m>=60: break
    if m>=60: break
rep.append('STA wavs=%d, Sil wavs=%d, sta groups=%d art groups=%d'%(n,m,len(bk.sta),len(bk.art)))
z.writestr('report.txt','\n'.join(rep)); z.close()
print('\n'.join(rep[-8:])); print('listo:',sys.argv[3],os.path.getsize(sys.argv[3])//1024,'KB')

