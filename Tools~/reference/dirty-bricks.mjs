// SPDX-License-Identifier: Apache-2.0
// Integer dirty-brick model against independent exhaustive brick intersection.
function runDirtyBrickTests(){
 let seed=0x465a3b17;const random=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
 let checks=0,scenarios=0;
 const randInt=(a,b)=>a+Math.floor(random()*(b-a+1));
 const verify=(v,m)=>{checks++;if(!v)throw Error(m);};
 for(let i=0;i<500;i++){
  const n=[8,16,32][randInt(0,2)],brick=[1,2,4,8][randInt(0,3)],dim=n/brick;
  const o=Array.from({length:3},()=>randInt(-60,60)),hi=o.map(x=>x+n);
  const changes=Array.from({length:randInt(1,8)},()=>{const lo=o.map(x=>x+randInt(-n,n*2)),end=lo.map(x=>x+randInt(1,n));return {lo,hi:end};});
  const actual=new Set(),expected=new Set();
  for(const c of changes){
   const lo=c.lo.map((x,k)=>Math.max(x,o[k])),end=c.hi.map((x,k)=>Math.min(x,hi[k]));
   if(lo.some((x,k)=>x>=end[k]))continue;
   const a=lo.map((x,k)=>Math.floor((x-o[k])/brick)),b=end.map((x,k)=>Math.floor((x-o[k]-1)/brick));
   for(let x=a[0];x<=b[0];x++)for(let y=a[1];y<=b[1];y++)for(let z=a[2];z<=b[2];z++)actual.add(x+dim*(y+dim*z));
  }
  for(let x=0;x<dim;x++)for(let y=0;y<dim;y++)for(let z=0;z<dim;z++){
   const lo=[x,y,z].map((v,k)=>o[k]+v*brick),end=lo.map(v=>v+brick);
   if(changes.some(c=>lo.every((v,k)=>v<c.hi[k]&&end[k]>c.lo[k])))expected.add(x+dim*(y+dim*z));
  }
  verify(actual.size===expected.size,"brick count mismatch");
  for(const a of expected)verify(actual.has(a),"missing dirty brick");
  scenarios++;
 }
 return {scenarios,checks,seed:"0x465a3b17"};
}
console.log(JSON.stringify(runDirtyBrickTests(),null,2));
