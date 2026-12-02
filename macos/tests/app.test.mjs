import test from 'node:test';
import assert from 'node:assert/strict';
import {JSDOM} from '../../web/node_modules/jsdom/lib/api.js';
import {prepare} from '../prepare.mjs';
import {mkdtemp,readFile,mkdir,rm} from 'node:fs/promises';
import {fileURLToPath,pathToFileURL} from 'node:url';
import path from 'node:path';
const root=fileURLToPath(new URL('../../',import.meta.url));
test('assembled Mac app can quit at login and use all offline pages with native persistence',async t=>{
 await mkdir(path.join(root,'work'),{recursive:true});const dir=await mkdtemp(path.join(root,'work/mac-runtime-')),out=path.join(dir,'Web');
 await prepare({output:out,config:{projectUrl:'https://abcdefghijklmnopqrst.supabase.co',publishableKey:'sb_publishable_abcdefghijklmnopqrst'}});
 const dom=new JSDOM(await readFile(path.join(out,'index.html'),'utf8'),{url:'http://127.0.0.1:47983/'}),{window}=dom;
 globalThis.window=window;globalThis.document=window.document;globalThis.location=window.location;globalThis.localStorage=window.localStorage;globalThis.sessionStorage=window.sessionStorage;
 globalThis.FormData=window.FormData;Object.defineProperty(globalThis,'navigator',{value:window.navigator,configurable:true});navigator.locks={};
 window.HTMLDialogElement.prototype.showModal=function(){this.setAttribute('open','');};window.HTMLDialogElement.prototype.close=function(){this.removeAttribute('open');};
 const channels=[],NativeChannel=globalThis.BroadcastChannel;globalThis.BroadcastChannel=class extends NativeChannel{constructor(name){super(name);channels.push(this);}};
 t.after(async()=>{window.dispatchEvent(new window.Event('pagehide'));channels.forEach(c=>c.close());dom.window.close();await rm(dir,{recursive:true,force:true});});
 const records=new Map();window.webkit={messageHandlers:{native:{postMessage({id,method,args}){setImmediate(()=>{try{
  let result=null;
  if(method==='getSettings')result={};
  else if(method==='loadLogin')result=null;
  else if(method==='clearLogin')result=true;
  else if(method==='loadRecord')result=structuredClone(records.get(args.key)||null);
  else if(method==='saveRecord'){const current=records.get(args.key);if((current?.revision??0)!==args.expectedRevision)throw Error('stale write');result={...structuredClone(args.record),revision:args.expectedRevision+1};records.set(args.key,result);}
  else if(method==='setWidgetData')result=true;
  else throw Error('Unexpected native method '+method);
  window.__shixuReply(id,result,null);
 }catch(e){window.__shixuReply(id,null,e.message);}});}}}};
 globalThis.fetch=async()=>Response.json({projectUrl:'https://abcdefghijklmnopqrst.supabase.co',publishableKey:'sb_publishable_abcdefghijklmnopqrst'});
 const until=async fn=>{for(let i=0;i<200;i++){if(fn())return;await new Promise(r=>setTimeout(r,5));}assert.fail('Mac app did not reach expected state');};
 await import(pathToFileURL(path.join(out,'app.mjs')).href);await until(()=>window.__shixuReady);
 assert.equal(await window.nativeEvent('pause'),true,'Quit from startup login must succeed');
 assert.match(await window.macSelfTest(),/passed/);
 assert.equal(records.get('local').data.Items.at(-1).Done,true);
 assert.ok(records.get('local').extra.Expenses);
 assert.equal(records.get('local').extra.FocusHistory.length,0,'Todo completion must not create study time');
});
