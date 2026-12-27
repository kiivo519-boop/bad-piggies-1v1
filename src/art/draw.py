# Draws the parts that the PC game does not have. 1 grid cell = 320 px while drawing, saved at 1/2.5 size.
import math,os
from PIL import Image,ImageDraw,ImageFilter
U=320; K=(38,40,44,255); OUT=os.path.dirname(os.path.abspath(__file__))
def canvas(w,h): im=Image.new('RGBA',(int(w*U),int(h*U)),(0,0,0,0)); return im,ImageDraw.Draw(im)
def save(im,name): im.resize((im.width*2//5,im.height*2//5),Image.LANCZOS).save(os.path.join(OUT,name+'.png'))
def rr(d,b,r,f,w=12): d.rounded_rectangle(b,r,fill=f,outline=K,width=w)
def poly(d,p,f,w=12): d.polygon(p,fill=f); d.line(p+[p[0],p[1]],fill=K,width=w,joint='curve')
G1,G2,G3=(96,100,108,255),(134,139,148,255),(66,69,76,255); L1,L2,L3=(150,200,50,255),(190,232,92,255),(84,150,40,255)
def gun():
    im,d=canvas(1.4,1.0); cx=205
    # base on the frame, white neck
    d.pieslice((cx-85,205,cx+85,375),180,360,fill=G1,outline=K,width=12)
    rr(d,(cx-46,190,cx+46,314),14,(236,238,240,255)); d.rectangle((cx+14,204,cx+34,302),fill=(196,200,206,255))
    d.line((cx-60,312,cx+60,312),fill=K,width=12)
    # flared back, green body, stepped barrel
    poly(d,[(28,62),(80,84),(80,176),(28,200)],G1); d.line((44,80,44,182),fill=G2,width=10)
    rr(d,(70,76,300,184),16,L1); d.rectangle((84,90,286,112),fill=L2); d.rectangle((84,156,286,172),fill=L3)
    rr(d,(284,64,322,196),10,G1); rr(d,(316,78,352,182),10,G2); rr(d,(346,100,420,160),10,G1); d.rectangle((356,110,410,120),fill=G2)
    d.ellipse((398,108,430,152),fill=(70,220,250,255),outline=K,width=8)
    # pivot arm
    rr(d,(cx-20,120,cx+20,214),10,G3); d.ellipse((cx-42,86,cx+42,170),fill=G1,outline=K,width=12); d.ellipse((cx-20,108,cx+20,148),fill=G2,outline=K,width=6)
    return im
def lever(up):
    # Steel plate with a slot and a red handle: up = forward, down = reverse.
    im,d=canvas(1,1); B=(26,26,294,294)
    plate=Image.new('RGBA',im.size,(0,0,0,0)); q=ImageDraw.Draw(plate)
    q.rounded_rectangle(B,16,fill=(180,181,183,255)); q.polygon([(20,236),(300,124),(300,300),(20,300)],fill=(146,147,150,255))
    mask=Image.new('L',im.size,0); ImageDraw.Draw(mask).rounded_rectangle(B,16,fill=255); im.paste(plate,(0,0),mask)
    d.rounded_rectangle((38,38,282,282),8,outline=(214,215,217,255),width=6); d.rounded_rectangle(B,16,outline=(66,68,71,255),width=14)
    for x in (50,270):
        for y in (50,270): d.ellipse((x-6,y-6,x+6,y+6),fill=(84,86,90,255))
    m=lambda y: y if up else 320-y
    def flip(points): return [(x,m(y)) for x,y in points]
    hi=flip([(112,104),(208,104),(200,272),(188,282),(132,282),(120,272)])
    d.line(hi+hi[:2],fill=(214,215,217,255),width=26,joint='curve'); poly(d,hi,(128,129,132,255),14)
    poly(d,flip([(124,120),(196,120),(192,150),(178,172),(142,172),(128,150)]),(92,94,98,255),12)
    y0,y1=sorted((m(56),m(138)))
    d.rounded_rectangle((52,y0,268,y1),18,fill=(214,0,18,255),outline=(112,0,10,255),width=12)
    return im
def track(phase,cells=3):
    im,d=canvas(cells,1); W=cells*U; y0,y1=36,300; r=(y1-y0)/2; x0,x1=16,W-16
    path=[]; straight=x1-x0-2*r; per=2*straight+2*math.pi*r
    def at(s,rad):
        s%=per
        if s<straight: return x0+r+s,(y0+y1)/2-rad,0
        s-=straight
        if s<math.pi*r: t=s/r-math.pi/2; return x1-r+rad*math.cos(t),(y0+y1)/2+rad*math.sin(t),math.degrees(t)+90
        s-=math.pi*r
        if s<straight: return x1-r-s,(y0+y1)/2+rad,180
        s-=straight; t=s/r+math.pi/2; return x0+r+rad*math.cos(t),(y0+y1)/2+rad*math.sin(t),math.degrees(t)+90
    n=round(per/52); step=per/n
    for i in range(n):  # cleats
        x,y,a=at(i*step+phase*step/3,r); a=math.radians(a); c,s=math.cos(a),math.sin(a)
        poly(d,[(x+c*u-s*v,y+s*u+c*v) for u,v in ((-17,-12),(17,-12),(17,14),(-17,14))],G3,8)
    d.rounded_rectangle((x0+6,y0+6,x1-6,y1-6),int(r-6),fill=G1,outline=K,width=12); d.rounded_rectangle((x0+42,y0+42,x1-42,y1-42),int(r-42),fill=(48,50,56,255),outline=K,width=10)
    m=cells+1
    for i in range(m):
        cx=x0+r+(x1-x0-2*r)*i/(m-1); cy=(y0+y1)/2; R=74
        d.ellipse((cx-R,cy-R,cx+R,cy+R),fill=(206,150,40,255),outline=K,width=12); d.ellipse((cx-44,cy-44,cx+44,cy+44),fill=(240,190,70,255),outline=K,width=7)
        for k in range(3):
            t=math.radians(k*60+phase*20); d.line((cx-40*math.cos(t),cy-40*math.sin(t),cx+40*math.cos(t),cy+40*math.sin(t)),fill=K,width=8)
        d.ellipse((cx-16,cy-16,cx+16,cy+16),fill=G2,outline=K,width=7)
    rr(d,(W/2-U*0.42,2,W/2+U*0.42,52),10,G2)
    return im
def lever_glyph():
    im=Image.new('RGBA',(U,U),(255,255,255,0)); d=ImageDraw.Draw(im); w=(255,255,255,255)
    d.rounded_rectangle((60,30,260,112),18,fill=w); d.polygon([(118,128),(202,128),(194,196),(126,196)],fill=w)
    d.line([(126,214),(134,290),(186,290),(194,214)],fill=w,width=18,joint='curve'); return im
def white(im):  # button glyph in the game's flat white style
    a=im.split()[3].point(lambda v:255 if v>90 else 0); lum=im.convert('L').point(lambda v:0 if v<60 else 255)
    from PIL import ImageChops
    glyph=ImageChops.multiply(a,lum); out=Image.new('RGBA',im.size,(255,255,255,0)); out.putalpha(glyph); return out
def square(im):
    s=max(im.size); o=Image.new('RGBA',(s,s),(0,0,0,0)); o.alpha_composite(im,((s-im.width)//2,(s-im.height)//2)); return o.resize((U,U),Image.LANCZOS)
g=gun(); save(g,'gun'); save(square(g),'gun_icon'); save(square(white(g)),'gun_button')
a,b=lever(True),lever(False); save(a,'gear'); save(b,'gear_back'); save(lever_glyph(),'gear_button')
for i in range(3): save(track(i),'track%d'%i)
t=track(0,2); save(square(t),'track_icon'); save(square(white(t)),'track_button')
im=Image.new('RGBA',(320,320),(0,0,0,0)); px=im.load()
for y in range(320):
    for x in range(320):
        q=math.hypot(x-160,y-160)/160
        if q<1:
            k=(1-q)**1.6; core=max(0,1-q*2.6); px[x,y]=(int(40+215*core),int(210+45*core),255,int(255*min(1,k*1.9)))
save(im,'shot')
s=Image.new('RGBA',(1100,560),(60,80,120,255)); x=10
for n in ('gun','gear','gear_back','track1'): i=Image.open(OUT+'/'+n+'.png'); s.alpha_composite(i,(x,20)); x+=i.width+20
x=10
for n in ('gun_icon','track_icon','gun_button','gear_button','track_button','shot'): i=Image.open(OUT+'/'+n+'.png'); s.alpha_composite(i,(x,220)); x+=i.width+20
s.resize((1650,840)).crop((0,0,1650,560)).save(os.environ['SHEET'])
