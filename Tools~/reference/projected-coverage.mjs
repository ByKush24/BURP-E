// SPDX-License-Identifier: Apache-2.0
// Double-precision model of both candidate enumerations, compared to independent clipping.
// Counts are algorithmic work estimates, not GPU timings or GPU shader validation.
function projectedCoverageTests(){
 const eps=1e-5,n=16,origin=[-8,-8,-8],end=origin.map(x=>x+n);
 let seed=0x73b1af42;const rand=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
 const sub=(a,b)=>a.map((x,i)=>x-b[i]),dot=(a,b)=>a.reduce((s,x,i)=>s+x*b[i],0),cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
 const basis=[[1,0,0],[0,1,0],[0,0,1]];
 function sat(t,p){const a=t.map(x=>x.map((v,i)=>v-p[i]-.5));const e=[sub(a[1],a[0]),sub(a[2],a[1]),sub(a[0],a[2])];return ![...basis,cross(e[0],e[1]),...e.flatMap(v=>basis.map(b=>cross(v,b)))].some(axis=>{const r=(.5+eps)*axis.reduce((s,x)=>s+Math.abs(x),0),q=a.map(v=>dot(v,axis));return Math.min(...q)>r||Math.max(...q)<-r;});}
 function clip(t,p){let poly=t.map(x=>x.map((v,i)=>v-p[i]-.5));for(let axis=0;axis<3;axis++)for(const sign of [-1,1]){let out=[];for(let i=0;i<poly.length;i++){const a=poly[i],b=poly[(i+1)%poly.length],da=.5+eps-sign*a[axis],db=.5+eps-sign*b[axis];if(da>=0)out.push(a);if((da>=0)!==(db>=0)){const f=da/(da-db);out.push(a.map((x,j)=>x+(b[j]-x)*f));}}poly=out;if(!poly.length)return false;}return true;}
 function candidates(t,project){const low=origin.map((o,i)=>Math.min(...t.map(v=>v[i]))),high=end.map((o,i)=>Math.max(...t.map(v=>v[i])));if(low.some((v,i)=>v>end[i]+eps||high[i]<origin[i]-eps))return [];const first=low.map((x,i)=>Math.floor(Math.max(x-eps,origin[i]))),last=high.map((x,i)=>Math.floor(Math.min(x+eps,end[i]-1)));if(first.some((x,i)=>x>last[i]))return [];const normal=cross(sub(t[1],t[0]),sub(t[2],t[0])),abs=normal.map(Math.abs),axis=abs.indexOf(Math.max(...abs)),u=(axis+1)%3,v=(axis+2)%3;let result=[];
 if(!project||abs[axis]<1e-8){for(let x=first[0];x<=last[0];x++)for(let y=first[1];y<=last[1];y++)for(let z=first[2];z<=last[2];z++)result.push([x,y,z]);return result;}
 const su=-normal[u]/normal[axis],sv=-normal[v]/normal[axis],radius=(.5+eps)*(Math.abs(su)+Math.abs(sv))+4*eps;
 for(let i=first[u];i<=last[u];i++)for(let j=first[v];j<=last[v];j++){let p=first.slice();p[u]=i;p[v]=j;const z=t[0][axis]+su*(i+.5-t[0][u])+sv*(j+.5-t[0][v]),lo=Math.max(z-radius,first[axis]),hi=Math.min(z+radius,last[axis]+1);if(lo>hi)continue;for(let k=Math.max(first[axis],Math.floor(lo-eps));k<=Math.min(last[axis],Math.floor(hi+eps));k++){p[axis]=k;result.push(p.slice());}}
 return result;}
 const tests=[[[-7,-6,-7],[7,-6,-7],[0,7,7]],[[0,-7,-7],[0,7,-7],[0,0,7]],[[0,0,0],[0,0,0],[0,0,0]],[[-4,-4,-4],[4,4,4],[4,4,4]],[[8,0,0],[8,1,0],[8,0,1]],[[9,0,0],[9,1,0],[9,0,1]]];for(let i=0;i<200;i++)tests.push(Array.from({length:3},()=>Array.from({length:3},()=>Math.floor(rand()*81-40)*.25)));
 let checks=0,baseline=0,projected=0,occupied=0;
 for(const t of tests){const a=candidates(t,false),b=candidates(t,true),as=new Set(a.filter(p=>sat(t,p)).map(p=>p.join(","))),bs=new Set(b.filter(p=>sat(t,p)).map(p=>p.join(",")));baseline+=a.length;projected+=b.length;
 for(let x=origin[0];x<end[0];x++)for(let y=origin[1];y<end[1];y++)for(let z=origin[2];z<end[2];z++){const p=[x,y,z],key=p.join(","),expected=clip(t,p);if(as.has(key)!==expected||bs.has(key)!==expected)throw Error("coverage mismatch "+JSON.stringify({t,p,expected,base:as.has(key),projected:bs.has(key)}));checks+=2;if(expected)occupied++;}}
 return {triangles:tests.length,coverageComparisons:checks,baselineCandidates:baseline,projectedCandidates:projected,reductionPercent:100*(1-projected/baseline),occupied,seed:"0x73b1af42"};
}
console.log(JSON.stringify(projectedCoverageTests(),null,2));
