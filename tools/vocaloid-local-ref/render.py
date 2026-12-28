import numpy as np, dsp
FS=dsp.FS
class Prep:
    """a unit audio with analysis, split at its boundary"""
    def __init__(s,x,f0hz):
        s.x=x; s.f0hz=f0hz
        f0,hop=dsp.f0_track(x); s.f0=f0; s.hop=hop
        s.m,s.p,s.v=dsp.pitch_marks(x,f0,hop)
        s.b=dsp.boundary(x)
        # snap boundary to nearest mark
        if len(s.m): s.b=int(s.m[int(np.argmin(np.abs(s.m-s.b)))])
class Voice:
    def __init__(s,bank):
        s.bank=bank; s.f=open(bank.ddb,'rb'); s.cache={}
    def pick(s,l,r,hz):
        lst=[e for e in s.bank.art.get((l,r),[]) if s.bank.resolve(e,s.f)]
        if not lst: return None
        best=None
        for e in lst:
            key=id(e)
            if key not in s.cache:
                x=s.bank.audio(e,s.f); f0,_=dsp.f0_track(x[:min(len(x),8820)])
                v=f0[f0>0]; s.cache[key]=(float(np.median(v)) if len(v) else 200.0)
            d=abs(12*np.log2(max(hz,1)/s.cache[key]))
            if best is None or d<best[0]: best=(d,e,s.cache[key])
        e=best[1]; ck=('P',id(e))
        if ck not in s.cache: s.cache[ck]=Prep(s.bank.audio(e,s.f),best[2])
        return s.cache[ck]
def pick_sta(voice,pid,hz):
    lst=[e for e in voice.bank.sta.get(pid,[]) if voice.bank.resolve(e,voice.f)]
    if not lst: return None
    best=None
    for e in lst:
        key=('H',id(e))
        if key not in voice.cache:
            x=voice.bank.audio(e,voice.f); f0,_=dsp.f0_track(x[:min(len(x),8820)]); v=f0[f0>0]
            voice.cache[key]=float(np.median(v)) if len(v) else 0.0
        if voice.cache[key]<=0: continue
        d=abs(12*np.log2(max(hz,1)/voice.cache[key]))
        if best is None or d<best[0]: best=(d,e)
    if best is None: return None
    ck=('S',id(best[1]))
    if ck not in voice.cache:
        x=voice.bank.audio(best[1],voice.f); f0,hop=dsp.f0_track(x); m,p,v=dsp.pitch_marks(x,f0,hop)
        voice.cache[ck]=(x,m,p,v)
    return voice.cache[ck]
def shift_part(pr, lo, hi, out_len, tmap_in, f_out, t0_abs):
    """psola on analysis marks restricted to [lo,hi)"""
    sel=(pr.m>=lo)&(pr.m<hi)
    if sel.sum()<2: return np.zeros(out_len)
    m=pr.m[sel]; p=pr.p[sel]; v=pr.v[sel]
    return dsp.psola(pr.x,m,p,v,out_len,lambda t: lo+tmap_in(t), lambda t:f_out(t0_abs+t))
def xfade_join(a,b,n):
    """append b to a with crossfade of n samples, aligning b by xcorr within +-n/2"""
    if len(a)==0: return b
    if len(b)==0: return a
    n=min(n,len(a),len(b))
    if n<8: return np.concatenate([a,b])
    best=0; bs=-1e9
    for sh in range(-n//2,n//2+1,2):
        i0=len(a)-n+sh
        if i0<0 or sh<0 and False: continue
        seg_a=a[i0:i0+n]; seg_b=b[:len(seg_a)]
        sc=np.dot(seg_a,seg_b)/(np.sqrt(np.dot(seg_a,seg_a)*np.dot(seg_b,seg_b))+1e-9)
        if sc>bs: bs=sc;best=sh
    ov=len(a)-n+best
    out=np.zeros(max(len(a),ov+len(b)))
    out[:len(a)]=a
    w=np.hanning(2*n)[:n]
    k=min(n,len(a)-ov)
    if ov<0: ov=0
    k=min(n,len(a)-ov,len(b))
    fade=np.linspace(0,1,k)
    out[ov:ov+k]=a[ov:ov+k]*(1-fade)+b[:k]*fade
    out[ov+k:ov+len(b)]=b[k:]
    return out[:max(len(a),ov+len(b))]
def render(voice, ph, d_ms, pitch_hz, sil_id=None):
    """ph: ids (no Sil); d_ms: requested duration per phoneme; pitch_hz(t_ms)->Hz. returns float32 @44.1k"""
    n=len(ph); carry=0.0; t_ms=0.0; bodies=[]; ph_ids_list=[]
    for i in range(n):
        hz=pitch_hz(t_ms)
        left=ph[i-1] if i>0 else sil_id; right=ph[i+1] if i+1<n else sil_id
        if ph[i]==sil_id:
            bodies.append((None,None,np.zeros(0),np.zeros(0),d_ms[i]+carry,False,t_ms,True)); ph_ids_list.append(ph[i]); t_ms+=d_ms[i]+carry; carry=0.0; continue
        R=voice.pick(left,ph[i],hz) if left is not None else None
        L=voice.pick(ph[i],right,hz) if right is not None else None
        rpart=R.x[R.b:] if R else np.zeros(0); lpart=L.x[:L.b] if L else np.zeros(0)
        nat=(len(rpart)+len(lpart))/FS*1000
        want=d_ms[i]+carry
        # sustainable if the body is mostly voiced
        def voiced_frac(P,lo,hi):
            if P is None: return 0
            a=int(lo/P.hop); b=max(a+1,int(hi/P.hop)); w=P.f0[a:b]
            return float((w>0).mean()) if len(w) else 0
        vf=np.mean([x for x in (voiced_frac(R,R.b if R else 0,len(R.x) if R else 0), voiced_frac(L,0,L.b if L else 0)) if x is not None] or [0])
        sustain=(ph[i] in voice.bank.sta) or vf>0.7 and False
        if sustain: act=max(want,0.5*nat); carry=0.0
        else:
            act=min(max(want,0.6*nat),1.6*nat) if nat>0 else want; carry=want-act
        bodies.append((R,L,rpart,lpart,act,sustain,t_ms,False)); ph_ids_list.append(ph[i]); t_ms+=act
    total=int(t_ms/1000*FS)+1
    out=np.zeros(total+FS)
    pos=0
    parts=[]
    for i_body,(R,L,rp,lp,act,sus,t0,silent) in enumerate(bodies):
        alen=int(act/1000*FS)+(int(0.008*FS) if len(parts)<len(bodies)-1 else 0)
        if silent:
            parts.append(np.zeros(alen)); continue
        f_abs=lambda t,t0=t0: pitch_hz((t0)+t*1000.0/FS)  # per body local sample->abs
        segs=[]
        # shift each half to the target pitch, keep natural length unless stretching region
        lr=len(rp); ll=len(lp)
        # total natural length
        nl=lr+ll
        if nl==0:
            parts.append(np.zeros(alen)); continue
        M=alen-nl
        sta=pick_sta(voice,ph_ids_list[i_body],pitch_hz(t0)) if (sus and M>int(0.04*FS) and voice.bank.names.get(ph_ids_list[i_body]) in ('a','i','M','e','o')) else None
        tail=False
        if sta is None and sus and M>int(0.02*FS) and R is not None and lr>int(0.08*FS):
            sta=(rp,np.asarray(R.m)-R.b,np.asarray(R.p),np.asarray(R.v)); tail=True
        if sta is not None:
            sx,sm,sp,sv=sta
            lo=int(0.12*len(sx)); hi=int(0.88*len(sx))
            if tail: lo=len(sx)-int(0.07*FS); hi=len(sx)-int(0.01*FS)
            sel=(sm>=lo)&(sm<hi)
            if sel.sum()>=4:
                def part(xs,mk,pr,vo,n,t_start):
                    return dsp.psola(xs,np.array(mk),np.array(pr),np.array(vo),n,lambda t:t,lambda t:pitch_hz(t_start+t*1000.0/FS))
                pieces=[]
                if R is not None and lr>0:
                    sel_r=R.m>=R.b
                    pieces.append(part(rp,R.m[sel_r]-R.b,R.p[sel_r],R.v[sel_r],lr,t0))
                mid_len=alen-lr-ll
                mid=np.zeros(0); tt=t0+lr*1000.0/FS
                unit=sx[lo:hi]; um=sm[sel]-lo; up=sp[sel]; uv=sv[sel]
                while len(mid)<mid_len+int(0.02*FS):
                    seg=part(unit,um,up,uv,len(unit),tt+len(mid)*1000.0/FS)
                    mid=seg if len(mid)==0 else xfade_join(mid,seg,int(0.012*FS))
                pieces.append(mid[:mid_len])
                if L is not None and ll>0:
                    sel_l=L.m<L.b
                    pieces.append(part(lp,L.m[sel_l]+0,L.p[sel_l],L.v[sel_l],ll,t0+(lr+mid_len)*1000.0/FS))
                y=pieces[0]
                for pc in pieces[1:]: y=xfade_join(y,pc,int(0.012*FS))
                parts.append(y); continue
        # build raw joined body at target pitch with nonuniform time map
        if sus and alen>nl:
            k1=lr-min(lr,int(0.06*FS)); k2=lr+min(ll,int(0.06*FS))
            S=alen-(nl-(k2-k1)); s=S/max(k2-k1,1)
            def tmap(t,k1=k1,k2=k2,S=S,s=s,nl=nl,lr=lr):
                if t<k1: return t
                if t<k1+S: return k1+(t-k1)/s
                return k2+(t-k1-S)
        else:
            sc=alen/nl
            def tmap(t,sc=sc): return t/sc
        # joined analysis: concatenate marks of R part then L part
        mr=[];pr_=[];vr=[]
        xs=[]
        off=0
        if R:
            sel=R.m>=R.b
            mr+=list(R.m[sel]-R.b); pr_+=list(R.p[sel]); vr+=list(R.v[sel]); xs.append(rp)
        if L:
            sel=L.m<L.b
            mr+=list(L.m[sel]+len(rp)); pr_+=list(L.p[sel]); vr+=list(L.v[sel]); xs.append(lp)
        x=np.concatenate(xs) if xs else np.zeros(0)
        # joint region mismatch smoothing is done by overlapping window at the junction (marks keep their own signal)
        if len(mr)<2:
            parts.append(np.zeros(alen)); continue
        y=dsp.psola(x,np.array(mr),np.array(pr_),np.array(vr),alen,tmap,lambda t,f=f_abs: f(t))
        parts.append(y)
    # level matching: bring voiced bodies to a common RMS, boost consonants, fade ends
    def _rms(p):
        a=p[len(p)//4:3*len(p)//4]
        return float(np.sqrt(np.mean(a**2))) if len(a) else 0.0
    vr=[_rms(p) for k,p in enumerate(parts) if bodies[k][5] and not bodies[k][7]]
    if vr:
        tgt=float(np.median(vr))
        for k,p in enumerate(parts):
            if bodies[k][7]: continue
            if bodies[k][5]:
                r=_rms(p)
                if r>1e-6: parts[k]=p*float(np.clip(tgt/r,0.7,1.4))
            else:
                parts[k]=p*1.5
    res=parts[0]
    for p in parts[1:]:
        res=xfade_join(res,p,int(0.008*FS))
    fn=min(int(0.025*FS),len(res)//2)
    if fn>0:
        ramp=np.linspace(0,1,fn); res[:fn]*=ramp; res[-fn:]*=ramp[::-1]
    pk=float(np.max(np.abs(res))) if len(res) else 0
    if pk>0.95: res=res*(0.95/pk)
    return res.astype(np.float32)

