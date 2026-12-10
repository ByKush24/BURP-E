// SPDX-License-Identifier: Apache-2.0
// CPU reference and independent correctness tests; never run in the game frame loop.
// Child order x + 2*y + 4*z, premultiplied linear radiance plus opacity.
// This is original reference code, not a GPU implementation.
function sub(a,b){return a.map((v,i)=>v-b[i]);}

function dot(a,b){return a.reduce((s,v,i)=>s+v*b[i],0);}

function cross(a,b){return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];}

function triangleBoxSAT(triangle,center,half){
  const t=triangle.map(v=>sub(v,center)), e=[sub(t[1],t[0]),sub(t[2],t[1]),sub(t[0],t[2])], basis=[[1,0,0],[0,1,0],[0,0,1]];
  const axes=[...basis,cross(e[0],e[1]),...e.flatMap(v=>basis.map(b=>cross(v,b)))];
  for(const a of axes){
    const len=Math.sqrt(dot(a,a)); if(len===0)continue;
    const p=t.map(v=>dot(v,a)), r=dot(half,a.map(Math.abs));
    if(Math.min(...p)>r+1e-10*len||Math.max(...p)<-r-1e-10*len)return false;
  }
  return true;
}

function triangleBoxClip(triangle,center,half){
  let poly=triangle.map(v=>sub(v,center));
  for(let axis=0;axis<3;axis++)for(const sign of [-1,1]){
    if(!poly.length)return false;
    const out=[];
    for(let i=0;i<poly.length;i++){
      const a=poly[i],b=poly[(i+1)%poly.length],da=half[axis]-sign*a[axis],db=half[axis]-sign*b[axis];
      if(da>=0)out.push(a);
      if((da>=0)!==(db>=0)){const t=da/(da-db);out.push(a.map((v,k)=>v+(b[k]-v)*t));}
    }
    poly=out;
  }
  return poly.length>0;
}

function mod(n,d){return ((n%d)+d)%d;}

function clipAddress(world,n){return world.map(v=>mod(v,n));}

function dirtySlabs(oldOrigin,newOrigin,n){
  const lo=newOrigin.slice(),hi=newOrigin.map(v=>v+n);
  const ilo=lo.map((v,i)=>Math.max(v,oldOrigin[i])),ihi=hi.map((v,i)=>Math.min(v,oldOrigin[i]+n));
  if(ilo.some((v,i)=>v>=ihi[i]))return [{lo,hi}];
  const regions=[];
  for(let axis=0;axis<3;axis++){
    if(lo[axis]<ilo[axis]){const end=hi.slice();end[axis]=ilo[axis];regions.push({lo:lo.slice(),hi:end});}
    if(ihi[axis]<hi[axis]){const start=lo.slice();start[axis]=ihi[axis];regions.push({lo:start,hi:hi.slice()});}
    lo[axis]=ilo[axis];hi[axis]=ihi[axis];
  }
  return regions;
}

function composite(front,back){return front.map((v,i)=>v+(1-front[3])*back[i]);}

function directionalMip(children,axis,sign){
  const other=[0,1,2].filter(i=>i!==axis),out=[0,0,0,0];
  for(let a=0;a<2;a++)for(let b=0;b<2;b++){
    const f=[0,0,0];f[other[0]]=a;f[other[1]]=b;f[axis]=sign>0?0:1;
    const k=f[0]+2*f[1]+4*f[2],q=k+(sign>0?1:-1)*(1<<axis);
    const v=composite(children[k],children[q]);for(let j=0;j<4;j++)out[j]+=v[j]/4;
  }
  return out;
}

function runReferenceTests(){
  let checks=0; const assert=(v,msg)=>{checks++;if(!v)throw new Error(msg);};
  const close=(a,b)=>a.every((v,i)=>Math.abs(v-b[i])<1e-9);
  let seed=0x13579bdf;const rand=()=>{seed=(Math.imul(1664525,seed)+1013904223)>>>0;return seed/4294967296;};
  const cases=[
    {t:[[0,0,0],[.2,.2,0],[.4,0,0]],e:true},
    {t:[[2,0,0],[3,1,0],[2,0,1]],e:false},
    {t:[[-2,0,0],[2,0,0],[0,3,0]],e:true},
    {t:[[1,-2,0],[1,2,0],[1,0,3]],e:true},
    {t:[[1.01,-2,0],[1.01,2,0],[1.01,0,3]],e:false},
    {t:[[0,0,0],[0,0,0],[0,0,0]],e:true},
    {t:[[2,2,2],[2,2,2],[2,2,2]],e:false},
    {t:[[-2,-2,-2],[2,2,2],[2,2,2]],e:true}];
  for(const c of cases){assert(triangleBoxSAT(c.t,[0,0,0],[1,1,1])===c.e,"SAT fixture");assert(triangleBoxClip(c.t,[0,0,0],[1,1,1])===c.e,"clip fixture");}
  for(let j=0;j<5000;j++){
    const t=Array.from({length:3},()=>Array.from({length:3},()=>rand()*8-4)),c=Array.from({length:3},()=>rand()*4-2),h=Array.from({length:3},()=>.1+rand()*1.5);
    assert(triangleBoxSAT(t,c,h)===triangleBoxClip(t,c,h),"independent clipping disagreement "+j);
    const shift=[-31,17,5];assert(triangleBoxSAT(t,c,h)===triangleBoxSAT(t.map(v=>v.map((x,i)=>x+shift[i])),c.map((x,i)=>x+shift[i]),h),"translation invariance");
  }
  const enumerate=({lo,hi})=>{const out=[];for(let x=lo[0];x<hi[0];x++)for(let y=lo[1];y<hi[1];y++)for(let z=lo[2];z<hi[2];z++)out.push([x,y,z]);return out;};
  for(let j=0;j<300;j++){
    const n=2+Math.floor(rand()*7),old=Array.from({length:3},()=>Math.floor(rand()*40)-20),next=old.map(v=>v+Math.floor(rand()*2*n*2)-2*n);
    const oldSet=new Set(enumerate({lo:old,hi:old.map(v=>v+n)}).map(v=>v.join(",")));
    const newCells=enumerate({lo:next,hi:next.map(v=>v+n)}),expected=newCells.filter(v=>!oldSet.has(v.join(","))).map(v=>v.join(",")).sort();
    const actual=dirtySlabs(old,next,n).flatMap(enumerate).map(v=>v.join(",")).sort();
    assert(JSON.stringify(actual)===JSON.stringify(expected),"dirty region mismatch "+j);
    assert(new Set(newCells.map(v=>clipAddress(v,n).join(","))).size===n*n*n,"ring alias");
    assert(newCells.every(v=>clipAddress(v,n).every(k=>k>=0&&k<n)),"negative wrap");
  }
  const black=[0,0,0,0],red=[1,0,0,1],green=[0,1,0,1];
  for(let axis=0;axis<3;axis++){
    assert(close(directionalMip(Array(8).fill(black),axis,1),black),"empty mip");
    assert(close(directionalMip(Array(8).fill(red),axis,-1),red),"opaque constant mip");
    const children=Array.from({length:8},(_,i)=>(i&(1<<axis))?green:red);
    assert(close(directionalMip(children,axis,1),red),"near opaque blocks far");
    assert(close(directionalMip(children,axis,-1),green),"reverse direction");
    const half=[.5,0,0,.5];assert(close(directionalMip(Array(8).fill(half),axis,1),[.75,0,0,.75]),"premultiplied transmittance");
  }
  assert(close(composite([.25,0,0,.25],[0,.75,0,.75]),[.25,.5625,0,.8125]),"partial opacity composite");
  return {checks,randomTriangles:5000,clipmapMoves:300,seed:"0x13579bdf"};
}

console.log(JSON.stringify(runReferenceTests(),null,2));
