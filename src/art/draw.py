# Draws the parts that the PC game does not have. 1 grid cell = 320 px while drawing, saved at 1/2.5 size.
import math,os
from PIL import Image,ImageDraw,ImageFilter
U=320; K=(38,40,44,255); OUT=os.path.dirname(os.path.abspath(__file__))
def canvas(w,h): im=Image.new('RGBA',(int(w*U),int(h*U)),(0,0,0,0)); return im,ImageDraw.Draw(im)
def save(im,name): im.resize((im.width*2//5,im.height*2//5),Image.LANCZOS).save(os.path.join(OUT,name+'.png'))
def rr(d,b,r,f,w=12): d.rounded_rectangle(b,r,fill=f,outline=K,width=w)
def poly(d,p,f,w=12): d.polygon(p,fill=f); d.line(p+[p[0],p[1]],fill=K,width=w,joint='curve')
G1,G2,G3=(96,100,108,255),(134,139,148,255),(66,69,76,255); L1,L2,L3=(150,200,50,255),(190,232,92,255),(84,150,40,255)
def lerp(a,b,t): return tuple(int(a[k]+(b[k]-a[k])*t) for k in range(3))
def shaded(im,shape,stops,outline=12,edge=(44,44,46,255)):
    """Fills shape(draw, fill) with a vertical gradient and a soft dark outline, like the game's own metal."""
    mask=Image.new('L',im.size,0); shape(ImageDraw.Draw(mask),255); box=mask.getbbox(); y0,y1=box[1],box[3]
    g=Image.new('RGBA',im.size); d=ImageDraw.Draw(g)
    for y in range(y0,y1):
        t=(y-y0)/max(1,y1-y0-1)*(len(stops)-1); k=min(int(t),len(stops)-2); d.line((0,y,im.width,y),fill=lerp(stops[k],stops[k+1],t-k)+(255,))
    big=mask.filter(ImageFilter.MaxFilter(outline+1)) if outline else mask
    im.paste(Image.new('RGBA',im.size,edge),(0,0),big); im.paste(g,(0,0),mask)
STEEL=[(206,210,214),(150,155,161),(104,108,115)]; DARK=[(130,134,140),(84,88,95),(58,60,66)]; GREEN=[(204,238,110),(150,206,52),(92,152,34)]
OLIVE=[(176,182,110),(126,134,70),(84,90,46)]; BRASS=[(255,220,120),(226,168,58),(160,104,30)]
box=lambda b,r: (lambda d,f:d.rounded_rectangle(b,r,fill=f)); ball=lambda b:(lambda d,f:d.ellipse(b,fill=f)); shape=lambda p:(lambda d,f:d.polygon(p,fill=f))
def gun():
    im,d=canvas(1.5,1.0); cy=160
    shaded(im,shape([(22,cy-74),(82,cy-50),(82,cy+50),(22,cy+74)]),DARK)
    shaded(im,box((74,cy-56,318,cy+56),18),GREEN)
    d.rounded_rectangle((92,cy-44,300,cy-28),8,fill=(232,252,170,255))
    for x in (120,268): shaded(im,box((x,cy-62,x+26,cy+62),8),STEEL,8)
    shaded(im,box((310,cy-66,348,cy+66),10),DARK); shaded(im,box((344,cy-46,382,cy+46),10),STEEL); shaded(im,box((376,cy-30,452,cy+30),8),DARK)
    d.ellipse((430,cy-22,464,cy+22),fill=(44,44,46,255)); d.ellipse((436,cy-14,458,cy+14),fill=(96,232,255,255))
    shaded(im,ball((198-52,cy-52,198+52,cy+52)),STEEL); shaded(im,ball((198-24,cy-24,198+24,cy+24)),DARK,6)
    return im.crop((0,0,480,320))
def mortar():
    im,d=canvas(1.5,1.0); cy=160
    shaded(im,box((44,cy-62,150,cy+62),34),DARK); shaded(im,box((120,cy-52,404,cy+52),12),OLIVE)
    d.rounded_rectangle((140,cy-42,386,cy-28),6,fill=(214,218,150,255))
    for x in (168,300): shaded(im,box((x,cy-62,x+30,cy+62),8),DARK,8)
    shaded(im,box((392,cy-72,444,cy+72),12),STEEL); d.ellipse((426,cy-50,462,cy+50),fill=(44,44,46,255)); d.ellipse((434,cy-38,456,cy+38),fill=(20,20,22,255))
    shaded(im,ball((228-50,cy-50,228+50,cy+50)),STEEL); shaded(im,ball((228-22,cy-22,228+22,cy+22)),DARK,6)
    return im
def shell():
    im,d=canvas(0.7,0.7); shaded(im,shape([(20,70),(66,96),(66,128),(20,154)]),DARK,8); shaded(im,box((50,72,140,152),12),OLIVE,10); shaded(im,ball((92,72,208,152)),[(255,150,110),(214,60,40),(140,24,20)],10); shaded(im,box((104,66,124,158),4),BRASS,6); return im
def plate():
    # Half of a door: slides away from the middle. The striped edge is where the halves meet.
    im,d=canvas(0.44,0.5); W,H=im.size; shaded(im,box((12,8,W-12,H-8),12),[(168,172,178),(138,142,148),(116,120,127)],12)
    m=Image.new('L',im.size,0); ImageDraw.Draw(m).rectangle((20,H-52,W-20,H-16),fill=255); st=Image.new('RGBA',im.size,(246,196,40,255)); q=ImageDraw.Draw(st)
    for x in range(-60,W+60,48): q.polygon([(x,H),(x+24,H),(x+64,H-60),(x+40,H-60)],fill=(44,44,46,255))
    im.paste(st,(0,0),m)
    for x in (34,W-34): d.ellipse((x-8,26,x+8,42),fill=(84,88,94,255)); d.ellipse((x-6,24,x+2,32),fill=(220,224,228,255))
    d.line((34,64,W-34,64),fill=(104,108,114,255),width=6); d.line((34,72,W-34,72),fill=(196,200,205,255),width=5); return im
def ram():
    # A steel spike on a riveted base, pointing right.
    im,d=canvas(1.3,1.0); cy=160
    shaded(im,box((26,cy-112,96,cy+112),14),DARK)
    shaded(im,shape([(88,cy-92),(150,cy-84),(396,cy-10),(396,cy+10),(150,cy+84),(88,cy+92)]),STEEL)
    d.polygon([(100,cy-74),(150,cy-68),(372,cy-8),(150,cy-34),(100,cy-40)],fill=(236,239,242,255))
    for x in (148,226): d.line((x,cy-(84-(x-148)*0.3),x,cy+(84-(x-148)*0.3)),fill=(74,78,84,255),width=9)
    for y in (cy-78,cy,cy+78): d.ellipse((48,y-13,74,y+13),fill=(196,200,205,255),outline=(44,44,46,255),width=5)
    return im
def blade():
    im,d=canvas(1.2,1.2); c=192; n=14; pts=[]
    for k in range(n):
        a=2*math.pi*k/n; pts+= [(c+176*math.cos(a),c+176*math.sin(a)),(c+136*math.cos(a+0.30),c+136*math.sin(a+0.30))]
    shaded(im,shape(pts),[(226,230,234),(172,177,183),(132,137,144)],10)
    d.ellipse((c-104,c-104,c+104,c+104),outline=(112,117,124,255),width=7)
    for k in range(4):
        a=math.pi/4+k*math.pi/2; x,y=c+72*math.cos(a),c+72*math.sin(a); d.ellipse((x-17,y-17,x+17,y+17),fill=(70,73,79,255))
    shaded(im,ball((c-36,c-36,c+36,c+36)),[(240,96,70),(206,40,30),(140,20,18)],10); d.ellipse((c-10,c-10,c+10,c+10),fill=(44,44,46,255)); return im
def saw_arm():
    im,d=canvas(1,1); shaded(im,box((38,96,238,224),26),[(250,206,84),(232,170,46),(176,116,24)]); d.rounded_rectangle((56,108,220,122),6,fill=(255,238,168,255))
    for x in (74,): d.ellipse((x-11,149,x+11,171),fill=(90,64,20,255))
    return im
def saw_icon():
    im,_=canvas(1.6,1.6); a=saw_arm(); im.alpha_composite(a,(20,96)); im.alpha_composite(blade(),(118,64)); return im.resize((U,U),Image.LANCZOS)
def detach(colour):
    # Same look as the mobile game's separators: a coloured ring around a grey hub.
    im,d=canvas(1,1); c=160
    d.ellipse((c-86,c-86,c+86,c+86),fill=(74,75,78,255)); d.ellipse((c-70,c-70,c+70,c+70),fill=colour+(255,))
    d.ellipse((c-27,c-27,c+27,c+27),fill=(74,75,78,255))
    d.line((c+30,c-46,c+47,c-30),fill=WH,width=9); d.line((c-42,c+28,c-30,c+42),fill=WH,width=9)
    for x,y in ((c+30,c-46),(c+47,c-30),(c-42,c+28),(c-30,c+42)): d.ellipse((x-4,y-4,x+4,y+4),fill=WH)
    return im
def detach_button(colour):
    im=detach(colour); o,_=canvas(1,1); big=im.crop((60,60,260,260)).resize((250,250),Image.LANCZOS); o.alpha_composite(big,(35,35)); return o
def saw_glyph(d):
    c=160; pts=[]
    for k in range(12): a=2*math.pi*k/12; pts+=[(c+136*math.cos(a),c+136*math.sin(a)),(c+100*math.cos(a+.33),c+100*math.sin(a+.33))]
    d.polygon(pts,fill=WH); d.ellipse((c-44,c-44,c+44,c+44),fill=(255,255,255,0)); d.ellipse((c-20,c-20,c+20,c+20),fill=WH)
def door():
    im,_=canvas(1,1); h=plate(); im.alpha_composite(h,((U-h.width)//2,0)); im.alpha_composite(h.transpose(Image.FLIP_TOP_BOTTOM),((U-h.width)//2,U//2)); return im
def disc():
    im,d=canvas(1,1); shaded(im,ball((14,14,306,306)),[(150,216,72),(122,196,54),(112,178,48)],14,(74,110,34,255))
    m=Image.new('L',im.size,0); q=ImageDraw.Draw(m); q.ellipse((22,22,298,298),fill=255); q.ellipse((-60,-150,420,190),fill=0); im.paste(Image.new('RGBA',im.size,(110,172,50,255)),(0,0),m)
    d.ellipse((186,38,232,62),fill=(244,252,226,255)); return im
def glyph(points): 
    im=Image.new('RGBA',(U,U),(255,255,255,0)); d=ImageDraw.Draw(im); points(d); return im
WH=(255,255,255,255)
def gun_glyph(d):
    d.polygon([(20,104),(62,122),(62,198),(20,216)],fill=WH); d.rounded_rectangle((72,118,200,202),12,fill=WH); d.rounded_rectangle((210,110,232,210),6,fill=WH); d.rounded_rectangle((242,136,300,184),8,fill=WH)
    d.ellipse((108,132,164,188),fill=(255,255,255,0)); d.ellipse((120,144,152,176),fill=WH)
def mortar_glyph(d):
    d.polygon([(66,214),(108,256),(232,132),(190,90)],fill=WH); d.polygon([(178,64),(258,144),(276,126),(196,46)],fill=WH); d.ellipse((34,196,126,288),fill=WH)
    d.arc((120,20,330,230),200,250,fill=(255,255,255,0),width=2); d.ellipse((246,26,286,66),fill=WH)
def track_glyph(d):
    d.rounded_rectangle((18,92,302,228),68,outline=WH,width=26)
    for x in (92,160,228): d.ellipse((x-24,136,x+24,184),fill=WH)
    for x in range(78,250,34): d.rectangle((x,72,x+18,88),fill=WH); d.rectangle((x,232,x+18,248),fill=WH)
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
def square(im):
    s=max(im.size); o=Image.new('RGBA',(s,s),(0,0,0,0)); o.alpha_composite(im,((s-im.width)//2,(s-im.height)//2)); return o.resize((U,U),Image.LANCZOS)
g=gun(); save(g,'gun'); save(square(g),'gun_icon'); save(glyph(gun_glyph),'gun_button')
m=mortar(); save(m,'mortar'); save(square(m.rotate(0)).rotate(40,Image.BICUBIC),'mortar_icon'); save(glyph(mortar_glyph),'mortar_button'); save(shell(),'shell')
r=ram(); save(r,'ram'); save(square(r),'ram_icon'); save(blade(),'blade'); save(saw_arm(),'saw_arm'); save(saw_icon(),'saw_icon'); save(glyph(saw_glyph),'saw_button')
for i,q in enumerate([(240,238,44),(252,70,36),(32,122,250),(68,184,32)]): save(detach(q),'detach%d'%i); save(detach_button(q),'detach%d_button'%i)
save(plate(),'plate'); save(door(),'door_icon'); save(disc(),'disc')
a,b=lever(True),lever(False); save(a,'gear'); save(b,'gear_back'); save(lever_glyph(),'gear_button')
for i in range(3): save(track(i),'track%d'%i)
t=track(0,2); save(square(t),'track_icon'); save(glyph(track_glyph),'track_button')
im=Image.new('RGBA',(320,320),(0,0,0,0)); px=im.load()
for y in range(320):
    for x in range(320):
        q=math.hypot(x-160,y-160)/160
        if q<1: k=(1-q)**1.6; core=max(0,1-q*2.6); px[x,y]=(int(40+215*core),int(210+45*core),255,int(255*min(1,k*1.9)))
save(im,'shot')
s=Image.new('RGBA',(1500,480),(96,150,200,255)); x=10
for n in ('gun','ram','blade','saw_arm','saw_icon','detach0','detach1','detach2','detach3'): i=Image.open(OUT+'/'+n+'.png'); s.alpha_composite(i,(x,20)); x+=i.width+16
x=10
for n in ('ram_icon','saw_button','detach0_button','detach1_button','mortar_icon','door_icon'): i=Image.open(OUT+'/'+n+'.png'); s.alpha_composite(i,(x,240)); x+=i.width+16
s.save(os.environ['SHEET'])
