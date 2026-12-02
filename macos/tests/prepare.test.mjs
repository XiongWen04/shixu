import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtemp,readFile,readdir,writeFile,mkdir,rm} from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {prepare} from '../prepare.mjs';
const root=fileURLToPath(new URL('../../',import.meta.url));
const config={projectUrl:'https://abcdefghijklmnopqrst.supabase.co',publishableKey:'sb_publishable_abcdefghijklmnopqrst'};
test('native bundle is offline complete, includes full navigation and only public config',async()=>{
 await mkdir(path.join(root,'work'),{recursive:true});const dest=await mkdtemp(path.join(root,'work/mac-prepare-'));
 try{
  await prepare({output:path.join(dest,'Web'),config:{...config,password:'NEVER COPY',refresh_token:'PRIVATE'}});
  const html=await readFile(path.join(dest,'Web/index.html'),'utf8');
  for(const view of ['focus','stats','expenses','credits','appearance','widget','data'])assert.match(html,new RegExp('data-view="'+view+'"'));
  assert.match(html,/shixu-desktop/);assert.deepEqual(JSON.parse(await readFile(path.join(dest,'Web/config.json'),'utf8')),config);
  for(const file of ['app.mjs','core.mjs','api.mjs','storage.mjs','domain.mjs','features.mjs','features.css','native.mjs','assets/logo.png','assets/login.png','assets/skins/mountain.png','assets/skins/sunlit.png'])assert.ok((await readFile(path.join(dest,'Web',file))).length,file);
  const files=await readdir(path.join(dest,'Web'));assert.ok(!files.includes('tasks.json'));assert.ok(!files.includes('preferences.json'));
 }finally{await rm(dest,{recursive:true,force:true});}
});
test('refuses private server keys, invalid hosts, and nonempty output',async()=>{
 const dest=await mkdtemp(path.join(root,'work/mac-prepare-'));
 try{await assert.rejects(()=>prepare({output:path.join(dest,'bad'),config:{...config,publishableKey:'sb_secret_private'}}));
 await assert.rejects(()=>prepare({output:path.join(dest,'bad'),config:{...config,projectUrl:'http://evil.invalid'}}));
 await writeFile(path.join(dest,'keep'),'preserve');await assert.rejects(()=>prepare({output:dest,config}),/empty/);assert.equal(await readFile(path.join(dest,'keep'),'utf8'),'preserve');
 }finally{await rm(dest,{recursive:true,force:true});}
});
