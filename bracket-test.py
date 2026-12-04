import struct, sys
p=r'C:\Program Files (x86)\Steam\steamapps\common\Derail Valley\DerailValley_Data\resources.assets'
b=open(p,'rb').read(); pos=20
def rd(fmt):
 global pos
 v=struct.unpack_from('<'+fmt,b,pos);pos+=struct.calcsize('<'+fmt);return v[0] if len(v)==1 else v
def st():
 global pos
 e=b.index(0,pos);v=b[pos:e].decode(errors='replace');pos=e+1;return v
def string():
 global pos
 n=rd('i');v=b[pos:pos+n].decode(errors='replace');pos+=n;pos=(pos+3)&~3;return v
def ptr():return rd('iq')
version=st();platform=rd('i'); tree=rd('?'); n=rd('i'); types=[]
for i in range(n):
 cls=rd('i'); stripped=rd('?'); script=rd('h')
 if cls==114:pos+=16
 pos+=16
 types.append((cls,script))
n=rd('i'); objects={}
data=struct.unpack_from('>I',b,12)[0]
for i in range(n):
 pos=(pos+3)&~3
 pid=rd('q'); off,size,tid=rd('IIi');objects[pid]=(data+off,size,types[tid][0],tid)
scripts={}
gos={}; transforms={}
for pid,(off,size,cls,tid) in objects.items():
 try:
  pos=off
  if cls==115:
   name=string(); scripts[pid]=name
  if cls==1:
   count=rd('i'); comps=[ptr() for j in range(count)]; layer=rd('i'); name=string();gos[pid]=(name,comps)
  if cls==4: 
   go=ptr(); rot=rd('ffff'); loc=rd('fff'); scale=rd('fff'); count=rd('i'); children=[ptr() for _ in range(count)]; parent=ptr();transforms[pid]=(go,rot,loc,scale,children,parent)
 except:pass
def show(pid,depth=0):
 name,comps=gos[pid]
 print(' '*depth,name,pid)
 for f,c in comps:
  if f or c not in objects:continue
  off,size,cls,tid=objects[c]; pos0=off
  if cls==114:
   # script pointer at offset 16
   f,s=struct.unpack_from('<iq',b,off+16)
   print(' '*depth,' script',f,s,scripts.get(s), 'bytes',b[off+28:off+min(size,100)].hex())
  if cls==4 and c in transforms:
   _,rot,loc,scale,children,parent=transforms[c]
   print(' '*depth,' transform',rot,loc,scale)
   if depth<6:
    for f,child in children:
     if not f and child in transforms:
      g=transforms[child][0][1]
      if g in gos:show(g,depth+1)

import math
def add(a,b):return tuple(x+y for x,y in zip(a,b))
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def mul(a,k):return tuple(x*k for x in a)
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def unit(a):return mul(a,1/math.sqrt(dot(a,a)))
def qrot(q,v):
 x,y,z,w=q;t=mul(cross((x,y,z),v),2);return add(v,add(mul(t,w),cross((x,y,z),t)))
def matv(axes,v):return add(add(mul(axes[0],v[0]),mul(axes[1],v[1])),mul(axes[2],v[2]))
def go_transform(pid):
 for f,c in gos[pid][1]:
  if not f and c in transforms:return transforms[c]
def children(pid):return [transforms[c][0][1] for f,c in go_transform(pid)[4] if not f and c in transforms]
def child(pid,name):return next(g for g in children(pid) if gos[g][0]==name)
radio=91088
shapes=[]
for k in ('Base','Handle'):
 parent=child(radio,k)
 for g in children(parent):
  if not gos[g][0].startswith('Collider'):continue
  _,q,p,s,_,_=go_transform(g)
  for f,c in gos[g][1]:
   off,size,cls,tid=objects[c]
   if cls!=65:continue
   sx,sy,sz,cx,cy,cz=struct.unpack_from('<ffffff',b,off+28)
   shapes.append((add(p,qrot(q,(cx,cy,cz))),tuple(qrot(q,d) for d in ((1,0,0),(0,1,0),(0,0,1))),(sx/2,sy/2,sz/2)))
print('Stock structural boxes:',len(shapes))
for name in ('Mount70Long_Gadget','Mount90SquareBig_Gadget'):
 g=next(g for g in gos if gos[g][0]==name);_,q,p,s,_,_=go_transform(child(g,'attachment'))
 normal=mul(qrot(q,(0,0,1)),-1); up=qrot(q,(0,1,0));baseout=(0,0,-1)
 slide=unit(sub(baseout,mul(normal,dot(baseout,normal))));proj=dot(slide,baseout)
 print(name)
 for turn in range(4):
  a=math.pi*turn/2; tangent=add(mul(up,math.cos(a)),mul(cross(normal,up),math.sin(a)))
  axes=(cross(tangent,normal),tangent,normal)
  pos=sub(add(p,mul(normal,.003)),matv(axes,(0,.126,-.0495)))
  nearest=min(dot(add(pos,matv(axes,c)),baseout)-sum(abs(dot(matv(axes,d),baseout))*h for d,h in zip(dirs,half)) for c,dirs,half in shapes)
  local=tuple(dot(d,slide) for d in axes)
  limit=min([l/abs(x) for x,l in zip(local,(.247,.123,999)) if abs(x)>1e-4])
  travel=min(max(0,(.008-nearest)/proj),limit)
  final=nearest+proj*travel
  print(f'{turn*90:3} deg before={nearest*1000:7.1f} mm shift={travel*1000:6.1f} mm after={final*1000:5.1f} mm contact limit={limit*1000:5.1f} mm')
  assert final>=-.005,'base penetration'


# Flat plates have the same rear clearance at all quarter-turns.
for name in ('MountSquareBig_Gadget','MountSquare_Gadget'):
 g=next(g for g in gos if gos[g][0]==name);_,q,p,s,_,_=go_transform(child(g,'attachment'))
 normal=mul(qrot(q,(0,0,1)),-1);up=qrot(q,(0,1,0));baseout=(0,0,-1)
 print(name)
 for turn in range(4):
  a=math.pi*turn/2;tangent=add(mul(up,math.cos(a)),mul(cross(normal,up),math.sin(a)))
  axes=(cross(tangent,normal),tangent,normal)
  pos=sub(add(p,mul(normal,.003)),matv(axes,(0,.126,-.0495)))
  nearest=min(dot(add(pos,matv(axes,c)),baseout)-sum(abs(dot(matv(axes,d),baseout))*h for d,h in zip(dirs,half)) for c,dirs,half in shapes)
  print(f'{turn*90:3} deg structural backing clearance={nearest*1000:.1f} mm')
  assert nearest>=0,'base penetration'
