import re, struct, os
class Unit:
    __slots__=('kind','left','right','dur','frames','last_frame','snd_off','snd_len')
class Bank:
    def __init__(s, ddi_path, ddb_path):
        s.ddb=ddb_path; s.size=os.path.getsize(ddb_path)
        d=open(ddi_path,'rb').read(); s.ddi=d
        s.names={}; s.ids={}
        i=d.find(b'PHG25'); p=i+5+3
        ng=struct.unpack('<I',d[p:p+4])[0]; p+=4   # group count
        for _ in range(ng):
            ln=struct.unpack('<I',d[p:p+4])[0]; p+=4; p+=ln   # group name
            cnt=struct.unpack('<I',d[p:p+4])[0]; p+=4
            for _ in range(cnt):
                pid,ln=struct.unpack('<II',d[p:p+8]); p+=8
                nm=d[p:p+ln].decode('latin1'); p+=ln
                s.names[pid]=nm; s.ids[nm]=pid
            p+=4  # u32 0 before next group name length
            # layout: [0][len][name][count]; handled by skipping the leading 0 above
        s.art={}   # (left,right)->[Unit]
        s.sta={}   # pid->[Unit]
        s._parse()
    def _parse(s):
        d=s.ddi
        left=-1; cur=None
        tags=[(m.start(),m.group()[:4]) for m in re.finditer(rb'STAp|ARTu|STAu|ARTp|ART \x00\x00\x00\x00',d)]
        for k,(pos,t) in enumerate(tags):
            nxt=tags[k+1][0] if k+1<len(tags) else len(d)
            if t==b'ART ': left=struct.unpack('<I',d[pos+16:pos+20])[0]; cur=None
            elif t in (b'ARTu',b'STAu'):
                ints=struct.unpack('<10I',d[pos+4:pos+44]); cur=('A' if t==b'ARTu' else 'S', left if t==b'ARTu' else -1, ints[3])
            elif cur:
                e=s._entry(pos,nxt)
                if e is None: continue
                e.kind,e.left,e.right=cur
                (s.art.setdefault((e.left,e.right),[]) if cur[0]=='A' else s.sta.setdefault(e.right,[])).append(e)
    def _entry(s,pos,nxt):
        d=s.ddi
        j=d.find(b'EpR',pos,min(nxt,pos+400))
        if j<0: return None
        q=j+3
        if struct.unpack('<I',d[q:q+4])[0]==0xFFFFFFFF: q+=4
        n=struct.unpack('<I',d[q:q+4])[0]; q+=4
        if n<=0 or n>4000 or q+8*n>len(d): return None
        offs=struct.unpack('<%dQ'%n,d[q:q+8*n])
        e=Unit(); e.dur=struct.unpack('<d',d[pos+16:pos+24])[0]; e.frames=n; e.last_frame=offs[-1]
        e.snd_off=None; e.snd_len=0
        return e
    def resolve(s,e,f):
        if e.snd_off is not None: return e.snd_len>0
        if e.last_frame+8>s.size: e.snd_off=-1; return False
        f.seek(e.last_frame); h=f.read(8)
        if h[:4]!=b'FRM2': e.snd_off=-1; return False
        so=e.last_frame+struct.unpack('<I',h[4:8])[0]
        if so+18>s.size: e.snd_off=-1; return False
        f.seek(so); h=f.read(8)
        if h[:3]!=b'SND': e.snd_off=-1; return False
        ln=struct.unpack('<I',h[4:8])[0]
        if so+ln>s.size: e.snd_off=-1; return False
        e.snd_off=so; e.snd_len=ln
        return True
    def audio(s,e,f):
        import numpy as np
        if not s.resolve(e,f): return None
        f.seek(e.snd_off+18); b=f.read(e.snd_len-18)
        return np.frombuffer(b[:len(b)//2*2],dtype='<i2').astype(np.float32)/32768.0
