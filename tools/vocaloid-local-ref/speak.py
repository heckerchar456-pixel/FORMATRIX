#!/usr/bin/env python3
"""Reference renderer (same algorithm as OpenUtau.Core/VocaloidLocal) for a VOCALOID2-4 bank.
Usage: python3 speak.py CV_MIKU.ddi CV_MIKU.ddb out.wav "k a|C4|400" "4 a|D4|400" "k' i|E4|600"
Each item: X-SAMPA tokens | note | duration ms. Needs numpy."""
import sys, re, wave, numpy as np
sys.path.insert(0, __import__('os').path.dirname(__import__('os').path.abspath(__file__)))
from bank import Bank
import render
NOTE={'C':0,'D':2,'E':4,'F':5,'G':7,'A':9,'B':11}
def hz(n):
    m=re.fullmatch(r'([A-G])(#|b)?(-?\d)',n); s=NOTE[m.group(1)]+(1 if m.group(2)=='#' else -1 if m.group(2)=='b' else 0)
    return 440.0*2**((s+(int(m.group(3))+1)*12-69)/12)
def main():
    ddi,ddb,out=sys.argv[1:4]; items=sys.argv[4:]
    b=Bank(ddi,ddb); v=render.Voice(b); sil=b.ids['Sil']
    C=70.0; segs=[]; t=0.0; plan=[]   # (id,start,hz)
    for it in items:
        tok,note,dur=it.split('|'); ids=[b.ids[x] for x in tok.split()]
        k=next((i for i,x in enumerate(ids) if x in b.sta), len(ids)-1)
        vs=t; ve=t+float(dur)
        for j,x in enumerate(ids):
            if j<k: s=vs-(k-j)*C
            elif j==k: s=vs
            else: s=max(vs+30,ve-(len(ids)-1-j+0)*C)
            plan.append((x,s,hz(note)))
        t=ve
    plan.sort(key=lambda p:p[1])
    for i in range(1,len(plan)):
        if plan[i][1]<plan[i-1][1]+20: plan[i]=(plan[i][0],plan[i-1][1]+20,plan[i][2])
    plan.insert(0,(sil,plan[0][1]-100,plan[0][2])); plan.append((sil,t,plan[-1][2]))
    origin=plan[0][1]
    ph=[p[0] for p in plan]; d=[(plan[i+1][1]-plan[i][1]) for i in range(len(plan)-1)]+[100.0]
    def pitch(ms):
        a=origin+ms; cur=plan[0][2]
        for _,s,h in plan:
            if s<=a: cur=h
        return cur
    # Sil bodies are silent: drop them from the diphone list and render the ones between
    y=render.render(v,ph,d,pitch,sil_id=sil)
    y=y/max(1e-6,abs(y).max())*0.8
    w=wave.open(out,'wb'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100)
    w.writeframes((np.clip(y,-1,1)*32767).astype('<i2').tobytes()); w.close()
    print('wrote',out,len(y)/44100,'s')
main()
