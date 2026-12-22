import numpy as np
FS=44100
def f0_track(x, hop=220, win=882, fmin=70.0, fmax=800.0):
    """normalized autocorrelation; returns (f0[], voiced[]) per hop. f0 in Hz, 0 when unvoiced"""
    lo=int(FS/fmax); hi=int(FS/fmin)
    n=len(x); nf=n//hop+1
    f0=np.zeros(nf); r_=np.zeros(nf)
    for i in range(nf):
        c=i*hop; a=max(0,c-win//2); b=min(n,c+win//2)
        seg=x[a:b]
        if len(seg)<hi+lo: continue
        if np.dot(seg,seg)<1e-5*len(seg): continue
        best=0.0; bl=0; rs=[]
        m=len(seg)-hi
        e0=np.dot(seg[:m],seg[:m])
        for L in range(lo,hi+1):
            u=seg[L:L+m]; den=np.sqrt(e0*np.dot(u,u))+1e-12
            rs.append(np.dot(seg[:m],u)/den)
        rs=np.array(rs); mx=rs.max()
        if mx<0.55: continue
        # smallest lag whose local max >= 0.9*mx (avoid octave-down errors)
        L=None
        for j in range(1,len(rs)-1):
            if rs[j]>=rs[j-1] and rs[j]>=rs[j+1] and rs[j]>=0.9*mx: L=j; break
        if L is None: L=int(rs.argmax())
        # parabolic refinement
        j=L; d=rs[j-1]-2*rs[j]+rs[j+1] if 0<j<len(rs)-1 else 0
        off=0.5*(rs[j-1]-rs[j+1])/d if d!=0 else 0
        f0[i]=FS/(lo+j+off); r_[i]=rs[j]
    return f0,hop
def f0_at(f0,hop,t):
    i=t/hop; i0=int(np.floor(i)); 
    if i0<0 or i0>=len(f0)-1: return 0.0
    a,b=f0[i0],f0[i0+1]
    if a<=0 or b<=0: return a if a>0 and (i-i0)<0.5 else (b if b>0 and (i-i0)>=0.5 else 0.0)
    return a+(b-a)*(i-i0)
def pitch_marks(x,f0,hop):
    """(positions, periods, voiced) analysis marks."""
    n=len(x); marks=[]; per=[]; vo=[]
    t=0.0
    # start at first voiced hop, walk forward and backward is skipped: walk forward over whole signal
    pos=0.0
    while pos<n:
        f=f0_at(f0,hop,pos)
        if f>0:
            P=FS/f
            # refine: local abs-peak within +-0.3P (signed-consistent)
            a=int(max(0,pos-0.3*P)); b=int(min(n,pos+0.3*P+1))
            if b>a:
                seg=x[a:b]; k=int(np.argmax(seg)) if abs(seg.max())>=abs(seg.min()) else int(np.argmin(seg))
                pk=a+k
            else: pk=int(pos)
            marks.append(pk); per.append(P); vo.append(True)
            pos=pk+P
        else:
            P=441.0
            marks.append(int(pos)); per.append(P); vo.append(False)
            pos+=P
    # enforce increasing
    m2=[];p2=[];v2=[]
    for a,b,c in zip(marks,per,vo):
        if m2 and a<=m2[-1]: continue
        m2.append(a);p2.append(b);v2.append(c)
    return np.array(m2),np.array(p2),np.array(v2)
def feats(x,hop=220,win=441):
    nf=len(x)//hop+1; F=np.zeros((nf,3))
    for i in range(nf):
        c=i*hop; s=x[max(0,c-win//2):c+win//2]
        if len(s)<8: continue
        e=np.dot(s,s)/len(s)+1e-10
        zc=np.mean(np.abs(np.diff(np.sign(s))))*0.5
        d=np.diff(s); h=np.dot(d,d)/len(d)+1e-12
        F[i]=[0.5*np.log10(e)*2,zc*4,0.5*np.log10(h/e)]
    return F
def boundary(x):
    """change-point of 2 piecewise-constant segments on features; returns sample index"""
    F=feats(x); n=len(F)
    if n<6: return len(x)//2
    cs=np.cumsum(F,axis=0); cs2=np.cumsum(F*F,axis=0)
    best=None
    tot=cs[-1]; tot2=cs2[-1]
    for k in range(max(2,int(0.2*n)),min(n-2,int(0.8*n)+1)):
        l=cs[k-1]; l2=cs2[k-1]; r=tot-l; r2=tot2-l2
        sse=(l2-l*l/k).sum()+(r2-r*r/(n-k)).sum()
        if best is None or sse<best[0]: best=(sse,k)
    return int(best[1]*220)
def psola(x, marks, periods, voiced, out_len, tmap, f_out, fs=FS):
    """Overlap-add. tmap(t_out)->t_in (samples); f_out(t_out)->target Hz or 0 to keep analysis period."""
    out=np.zeros(out_len); w=np.zeros(out_len)
    t=0.0; guard=0
    while t<out_len and guard<10_000_000:
        guard+=1
        a=tmap(t)
        j=int(np.argmin(np.abs(marks-a)))
        Pa=periods[j]; 
        fo=f_out(t)
        Po=fs/fo if (fo>0 and voiced[j]) else Pa
        L=int(round(Pa))
        c=int(marks[j]); s0=c-L; s1=c+L
        win=np.hanning(2*L+1)
        lo=max(s0,0); hi=min(s1+1,len(x))
        seg=x[lo:hi]*win[lo-s0:hi-s0]
        o0=int(round(t))-L
        for arr,val in ((out,seg),(w,win[lo-s0:hi-s0])):
            a0=max(o0+(lo-s0),0); a1=min(o0+(lo-s0)+len(val),out_len)
            if a1>a0: arr[a0:a1]+=val[a0-(o0+(lo-s0)):a1-(o0+(lo-s0))]
        t+=Po
    w[w<1e-3]=1.0
    return out/w
