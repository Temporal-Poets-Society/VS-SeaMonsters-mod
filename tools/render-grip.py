"""Render the game's exported bone matrices beside Hansa's caravel collision grid.
Run the offline tests first to refresh docs/kraken-grip-pose.json. Requires Pillow.
"""
import base64, json, math, zlib
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from kraken_materials import MaterialRenderer

ROOT=Path(__file__).resolve().parents[1]
pose=json.loads((ROOT/'docs/kraken-grip-pose.json').read_text())
shape=json.loads((ROOT/'assets/seamonsters/shapes/entity/kraken.json').read_text())
ship=json.loads((ROOT/'.dependencies/ships-caravel.json').read_text())
materials=MaterialRenderer()
def add(a,b): return tuple(x+y for x,y in zip(a,b))
def sub(a,b): return tuple(x-y for x,y in zip(a,b))
def dot(a,b): return sum(x*y for x,y in zip(a,b))
def cross(a,b): return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def unit(a):
    n=math.sqrt(dot(a,a)); return tuple(v/max(n,1e-8) for v in a)
def rotate(v,rx,ry,rz):
    x,y,z=v; rx,ry,rz=map(math.radians,(rx,ry,rz))
    y,z=y*math.cos(rx)-z*math.sin(rx),y*math.sin(rx)+z*math.cos(rx)
    x,z=x*math.cos(ry)+z*math.sin(ry),-x*math.sin(ry)+z*math.cos(ry)
    x,y=x*math.cos(rz)-y*math.sin(rz),x*math.sin(rz)+y*math.cos(rz)
    return x,y,z
def skin(v,m): return tuple(sum(m[j*4+i]*v[j] for j in range(3))+m[12+i] for i in range(3))
def ship_local(v):
    x,y,z=sub(v,(.5,0,.5)); a=pose['modelYaw']+math.pi/2; c,s=math.cos(a),math.sin(a)
    x,y,z=add(pose['root'],(c*x+s*z,y,-s*x+c*z)); c,s=math.cos(pose['shipYaw']),math.sin(pose['shipYaw'])
    return x*s+z*c,y,-x*c+z*s
indices=[(0,4,6,2),(4,5,7,6),(1,3,7,5),(0,2,3,1),(2,6,7,3),(0,1,5,4)]
faces=['north','east','south','west','up','down']
polygons=[]
def visit(e,parent,bone):
    bone=e['name'] if e['name'] in pose['bones'] else bone
    lo=tuple(v/16 for v in e['from']); hi=tuple(v/16 for v in e['to']); pivot=tuple(v/16 for v in e['rotationOrigin'])
    def transform(v): return parent(add(rotate(sub(v,pivot),e.get('rotationX',0),e.get('rotationY',0),e.get('rotationZ',0)),pivot))
    vertices=[ship_local(skin(transform((x,y,z)),pose['bones'][bone])) for x in [lo[0],hi[0]] for y in [lo[1],hi[1]] for z in [lo[2],hi[2]]]
    for name,ids in zip(faces,indices):
        f=e.get('faces',{}).get(name)
        if f: polygons.append(([vertices[i] for i in ids],f,True))
    for child in e.get('children',[]): visit(child,lambda v,t=transform,l=lo:t(add(v,l)),bone)
visit(shape['elements'][0],lambda v:v,'root')

bits=zlib.decompress(base64.b64decode(ship['solid'])); nx,ny,nz=ship['gridSize']; ox,oy,oz=ship['gridOrigin']; voxel=ship['voxelSize']
middle=2.0
def solid(i,j,k):
    if not(0<=i<nx and 0<=j<ny and 0<=k<nz): return False
    n=(i*ny+j)*nz+k; return bool(bits[n//8]>>(n%8)&1)
neighbors=[(0,0,-1),(1,0,0),(0,0,1),(-1,0,0),(0,1,0),(0,-1,0)]
for i in range(nx):
    x=ox+i*voxel
    if abs(x-middle)>9: continue
    for j in range(ny):
        y=oy+j*voxel
        if y>ship['deckY']+8: continue
        for k in range(nz):
            if not solid(i,j,k): continue
            z=oz+k*voxel
            vv=[(xx,yy,zz) for xx in [x,x+voxel] for yy in [y,y+voxel] for zz in [z,z+voxel]]
            for ids,(di,dj,dk) in zip(indices,neighbors):
                if not solid(i+di,j+dj,k+dk):
                    color=(111,88,66) if y<ship['deckY'] else (150,129,99)
                    polygons.append(([vv[q] for q in ids],color,False))

factor=2; width,height=1600,1120
img=Image.new('RGB',(width*factor,height*factor),(17,31,42)); draw=ImageDraw.Draw(img)
font='C:/Windows/Fonts/segoeui.ttf'
def text(x,y,label,size=22,color=(177,200,211)):
    draw.text((x*factor,y*factor),label,font=ImageFont.truetype(font,size*factor),fill=color)
text(60,32,'KRAKEN / 90-DEGREE SIDE GRIP',38,(240,215,196))
text(60,92,'Actual animated model and Hansa caravel hull voxels — waist section shown',21)
forward=unit((-36,-18,43)); right=unit(cross(forward,(0,1,0))); up=unit(cross(right,forward)); light=unit((-1,2,-1))
center=(middle,-1,6)
def project(p):
    p=sub(p,center); return ((570+dot(p,right)*26)*factor,(520-dot(p,up)*26)*factor)
for vertices,color,monster in sorted(polygons,key=lambda p:dot(tuple(sum(v[i] for v in p[0])/4 for i in range(3)),forward),reverse=True):
    normal=unit(cross(sub(vertices[1],vertices[0]),sub(vertices[2],vertices[0])))
    brightness=.55+.45*abs(dot(normal,light))
    if monster:
        materials.draw(img,[project(v) for v in vertices],color,brightness)
    else:
        draw.polygon([project(v) for v in vertices],fill=tuple(int(c*brightness) for c in color))

# Cross-section uses the collision grid; the arm centrelines are the same paths used by the renderer.
text(1150,160,'COLLISION CROSS-SECTION',21,(240,215,196))
cx,cy,scale=1280,510,11
def section(z,y): return ((cx+z*scale)*factor,(cy-y*scale)*factor)
frame=max(0,min(nx-1,int((middle-ox)/voxel)))
for j in range(ny):
    y=oy+j*voxel
    if y>ship['deckY']+8: continue
    for k in range(nz):
        if solid(frame,j,k):
            z=oz+k*voxel
            draw.rectangle((section(z,y+voxel),section(z+voxel,y)),fill=(135,112,84))
for arm in pose['arms']:
    draw.line([section(p[2],p[1]) for p in arm],fill=(178,91,37),width=7*factor,joint='curve')
root_x,root_y,root_z=ship_local((.5,0,.5))
body_z=sorted([root_z+pose['side']*.3,root_z+pose['side']*8.1])
draw.ellipse((section(body_z[0],root_y+5.8),section(body_z[1],root_y-5.8)),fill=(65,56,48),outline=(178,91,37),width=2*factor)
draw.line((section(-10,0),section(25,0)),fill=(72,135,159),width=2*factor)
text(1150,880,'Mantle exposed at the broadside.',20)
text(1150,914,'Arms reach deck, hull and keel.',20)
text(1150,948,'Beak faces the hull amidships.',20)
text(60,1045,'Geometry preview, not a game screenshot. Pose and arm routes come from the game animation API.',20)
path=ROOT/'docs/kraken-grip.png'
img.resize((width,height),Image.Resampling.LANCZOS).save(path)
print(path)
