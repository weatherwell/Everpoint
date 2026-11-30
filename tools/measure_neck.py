"""Measures a fretboard picture for Everpoint (see docs/fretboard-art.md).

Usage: python3 tools/measure_neck.py src/Everpoint.App/Assets/fretboard.png out.json
Finds the neck's top/bottom edge per column (alpha) and the fret wires (bright vertical lines),
then prints the numbers to paste into src/Everpoint.App/Controls/NeckArtwork.cs. Pure Python, no packages.
"""
import zlib, struct, sys, json
def load(path):
    d=open(path,'rb').read(); i=8; idat=b''
    while i<len(d):
        n=struct.unpack('>I',d[i:i+4])[0]; t=d[i+4:i+8]; c=d[i+8:i+8+n]
        if t==b'IHDR': w,h,bd,ct=struct.unpack('>IIBB',c[:10])
        if t==b'IDAT': idat+=c
        i+=12+n
    raw=zlib.decompress(idat); bpp=4; stride=w*bpp; rows=[]; prev=bytearray(stride); p=0
    for y in range(h):
        f=raw[p]; line=bytearray(raw[p+1:p+1+stride]); p+=1+stride
        for x in range(stride):
            a=line[x-bpp] if x>=bpp else 0; b=prev[x]; c=prev[x-bpp] if x>=bpp else 0
            if f==1: line[x]=(line[x]+a)&255
            elif f==2: line[x]=(line[x]+b)&255
            elif f==3: line[x]=(line[x]+((a+b)>>1))&255
            elif f==4:
                pa=abs(b-c);pb=abs(a-c);pc=abs(a+b-2*c)
                pr=a if pa<=pb and pa<=pc else (b if pb<=pc else c)
                line[x]=(line[x]+pr)&255
        rows.append(line); prev=line
    return w,h,rows
w,h,rows=load(sys.argv[1])
def px(x,y): r=rows[y]; i=x*4; return r[i],r[i+1],r[i+2],r[i+3]
# opaque extent per column
top=[];bot=[]
for x in range(w):
    ys=[y for y in range(0,h,1) if px(x,y)[3]>128]
    top.append(ys[0] if ys else None); bot.append(ys[-1] if ys else None)
xs=[x for x in range(w) if top[x] is not None]
print("opaque x range",xs[0],xs[-1])
for x in [xs[0]+2,50,200,600,1000,1500,2000,xs[-1]-2]:
    print(x,top[x],bot[x])
# bright column score within neck (exclude 15% margins to skip edges)
score=[]
for x in range(w):
    if top[x] is None: score.append(0);continue
    t,b=top[x],bot[x]; n=0;cnt=0
    for y in range(t+5,b-5):
        r,g,bb,a=px(x,y); n+=1
        if (r+g+bb)/3>120: cnt+=1
    score.append(cnt/max(1,n))
# find runs above 0.5
runs=[];x=0
while x<w:
    if score[x]>0.5:
        s=x
        while x<w and score[x]>0.5: x+=1
        runs.append((s,x-1))
    x+=1
print("runs",len(runs))
print(json.dumps([(a,b,round((a+b)/2,1)) for a,b in runs]))
json.dump({"w":w,"h":h,"top":top,"bot":bot,"runs":runs},open(sys.argv[2],'w'))

# --- C# snippet ---
wires=[round((a+b)/2,1) for a,b in runs if b-a<=8]   # thin runs = nut face + fret wires
nut=max(b for a,b in runs if a<60)+0.5                 # fretboard side of the nut
frets=[c for c in wires if c>nut+20]
def fit(vals):
    pts=[(x,v) for x,v in enumerate(vals) if v is not None]
    n=len(pts); sx=sum(p[0] for p in pts); sy=sum(p[1] for p in pts)
    sxx=sum(p[0]**2 for p in pts); sxy=sum(p[0]*p[1] for p in pts)
    k=(n*sxy-sx*sy)/(n*sxx-sx*sx); c=(sy-k*sx)/n
    return c, c+k*(w-1)
t0,t1=fit(top); b0,b1=fit(bot)
print(f"// {w}x{h}px, nut at {nut}px, {len(frets)} frets")
print("FretLines = [" + ", ".join(f"{x/w:.4f}" for x in [nut]+frets) + "],")
print(f"TopAtNut = {t0/h:.4f}, TopAtEnd = {t1/h:.4f}, BottomAtNut = {(b0+1)/h:.4f}, BottomAtEnd = {(b1+1)/h:.4f},")
