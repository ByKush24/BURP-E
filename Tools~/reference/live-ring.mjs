// SPDX-License-Identifier: Apache-2.0
// CPU model of transactional dirty-brick/ring occupancy compared with full rebuild.
// Uses synthetic occupied cell boxes; not triangle, C# or GPU validation.
function validateLiveRing(){
  let seed=0x0a05f1c7;
  const rng=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
  const ri=(a,b)=>a+Math.floor(rng()*(b-a+1));
  const key=p=>p.join(",");
  const inside=(p,b)=>p.every((v,k)=>v>=b.lo[k]&&v<b.hi[k]);
  const cells=b=>{const out=[];for(let x=b.lo[0];x<b.hi[0];x++)for(let y=b.lo[1];y<b.hi[1];y++)for(let z=b.lo[2];z<b.hi[2];z++)out.push([x,y,z]);return out;};
  const volume=(o,n)=>({lo:o,hi:o.map(v=>v+n)});
  const mod=(a,n)=>((a%n)+n)%n;
  const addr=(p,n)=>mod(p[0],n)+n*(mod(p[1],n)+n*mod(p[2],n));
  const box=()=>{let lo=Array.from({length:3},()=>ri(-20,20));return {lo,hi:lo.map(v=>v+ri(1,7))};};
  let checks=0,snapshots=0,zeroDirty=0;
  for(let run=0;run<40;run++){
    const n=8,brick=2,dim=n/brick,ring=new Uint8Array(n*n*n);
    let origin=[-4,-4,-4],previous=null,objects=new Map(),nextId=0;
    for(let j=0;j<8;j++)objects.set(nextId++,box());
    for(let frame=0;frame<40;frame++){
      const delta=[];
      if(frame>0){
        const action=ri(0,5);
        if(action===0||action===1){let ids=[...objects.keys()];if(ids.length){let id=ids[ri(0,ids.length-1)],old=objects.get(id);delta.push(old);if(action===0){const b=box();objects.set(id,b);delta.push(b);}else objects.delete(id);}}
        else if(action===2){const b=box();objects.set(nextId++,b);delta.push(b);}
        else if(action===3)origin=origin.map(v=>v+ri(-3,3));
        else if(action===4)origin=origin.map(v=>v+ri(-20,20));
      }
      const v=volume(origin,n),dirty=new Set(),all=cells(v);
      function mark(p){const q=p.map((x,i)=>Math.floor((x-origin[i])/brick));dirty.add(q[0]+dim*(q[1]+dim*q[2]));}
      const brickId=p=>{const q=p.map((x,i)=>Math.floor((x-origin[i])/brick));return q[0]+dim*(q[1]+dim*q[2]);};
      for(const p of all)if(!previous||!inside(p,previous)||delta.some(b=>inside(p,b)))mark(p);
      if(!dirty.size)zeroDirty++;
      for(const p of all)if(dirty.has(brickId(p)))ring[addr(p,n)]=0;
      // Match instance dirty-bin culling: retain candidate if its current bounds
      // touches at least one dirty brick; only write dirty cells.
      for(const b of objects.values()){
        if(!all.some(p=>inside(p,b)&&dirty.has(brickId(p))))continue;
        for(const p of all)if(dirty.has(brickId(p))&&inside(p,b))ring[addr(p,n)]=1;
      }
      for(const p of all){const expected=[...objects.values()].some(b=>inside(p,b))?1:0;if(ring[addr(p,n)]!==expected)throw Error("live ring mismatch "+key(p));checks++;}
      snapshots++;previous=v;
    }
  }
  return {snapshots,checks,zeroDirty,seed:"0x0a05f1c7"};
}
console.log(JSON.stringify(validateLiveRing(),null,2));
