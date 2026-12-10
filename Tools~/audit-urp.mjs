// SPDX-License-Identifier: Apache-2.0
// Read-only local installed-source evidence collector. Node 18+.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';

const root=path.resolve(process.argv[2]||'.');
const candidates=[path.join(root,'Packages','com.unity.render-pipelines.universal')];
const cache=path.join(root,'Library','PackageCache');
if(fs.existsSync(cache)) for(const name of fs.readdirSync(cache))
  if(name.startsWith('com.unity.render-pipelines.universal@')) candidates.push(path.join(cache,name));
const found=candidates.filter(p=>fs.existsSync(path.join(p,'package.json'))).map(p=>({p,manifest:JSON.parse(fs.readFileSync(path.join(p,'package.json'),'utf8'))}));
const embedded=found.find(x=>x.p===candidates[0]);
const matches=found.filter(x=>x.manifest.version==='17.6.0');
const chosen=embedded||(matches.length===1?matches[0]:null);
if(!chosen){console.error('No unambiguous installed URP 17.6.0 package. Candidates:',found.map(x=>[x.p,x.manifest.version]));process.exit(2);}
const checks={
 'Shaders/Lit.shader':['_SCREEN_SPACE_IRRADIANCE','_ENVIRONMENTREFLECTIONS_OFF','_SPECULAR_SETUP'],
 'Shaders/LitGBufferPass.hlsl':['InitializeBakedGIData','GlobalIllumination','PackGBuffersBRDFData'],
 'ShaderLibrary/GBufferOutput.hlsl':['PackGBuffersBRDFData','packedSpecular','globalIllumination'],
 'ShaderLibrary/GBufferInput.hlsl':['GBufferDataToBRDFData','UnpackGBuffers'],
 'ShaderLibrary/GlobalIllumination.hlsl':['SAMPLE_GI','GlossyEnvironmentReflection','EnvironmentBRDF'],
 'Runtime/FrameData/UniversalResourceData.cs':['irradianceTexture','mainShadowsTexture','cameraNormalsTexture'],
 'Runtime/Passes/GBufferPass.cs':['irradianceTexture','ScreenSpaceIrradiance','UseTexture'],
 'Runtime/UniversalRendererRenderGraph.cs':['BeforeRenderingGbuffer','AfterRenderingGbuffer','m_DeferredPass.RecordRenderGraph'],
 'Runtime/StencilUsage.cs':['MaterialMask','MaterialLit','MaterialSimpleLit'],
 'Editor/ShaderScriptableStripper.cs':['StripUnusedFeatures_ScreenSpaceIrradiance','SURFACE_CACHE']
};
const rows=Object.entries(checks).map(([file,tokens])=>{
 const full=path.join(chosen.p,file);
 if(!fs.existsSync(full))return {file,missing:true};
 const data=fs.readFileSync(full),lines=data.toString('utf8').split(/\r?\n/);
 return {file,sha256:crypto.createHash('sha256').update(data).digest('hex'),gitBlobSha1:crypto.createHash('sha1').update('blob '+data.length+'\0').update(data).digest('hex'),anchors:tokens.map(token=>({token,lines:lines.flatMap((line,i)=>line.includes(token)?[i+1]:[])}))};
});
const projectVersionPath=path.join(root,'ProjectSettings','ProjectVersion.txt');
const result={root,packagePath:chosen.p,urpVersion:chosen.manifest.version,projectVersion:fs.existsSync(projectVersionPath)?fs.readFileSync(projectVersionPath,'utf8').trim():null,files:rows,disclaimer:'Read-only source inventory; not an API, shader compilation or runtime test.'};
console.log(JSON.stringify(result,null,2));
if(chosen.manifest.version!=='17.6.0'||rows.some(r=>r.missing||r.anchors.some(a=>!a.lines.length)))process.exitCode=1;
