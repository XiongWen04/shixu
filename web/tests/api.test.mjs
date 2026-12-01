import test from 'node:test';
import assert from 'node:assert/strict';
import {Cloud, syncAccount} from '../api.mjs';
import {empty} from '../core.mjs';
const config={projectUrl:'https://abcdefghijklmnopqrst.supabase.co',publishableKey:'sb_publishable_abcdefghijklmnopqrst'};
const user='01234567-89ab-cdef-0123-456789abcdef';
const session={access_token:'test',refresh_token:'refresh',expires_at:9999999999,user:{id:user,email:'example@example.invalid'}};
const row={user_id:user,revision:'a'.repeat(32),payload:'{"Protocol":1,"Items":[],"Series":[]}'};
test('CAS update includes old revision and refuses an empty update result',async()=>{
 let request;
 const cloud=new Cloud(config,async(url,opts)=>{request={url,opts};return Response.json([]);});
 await assert.rejects(()=>cloud.write(session,empty(),row),/其他设备/);
 assert.match(request.url,/revision=eq\.aaaaaaaa/);assert.equal(request.opts.method,'PATCH');
 assert.notEqual(JSON.parse(request.opts.body).revision,row.revision);
});
test('cloud rejects rows belonging to another user',async()=>{
 const cloud=new Cloud(config,async()=>Response.json([{...row,user_id:'bad'}]));
 await assert.rejects(()=>cloud.read(session),/账号/);
});
test('invalid auth returns safe message without leaking service response',async()=>{
 const cloud=new Cloud(config,async()=>Response.json({message:'private internal details'},{status:400}));
 await assert.rejects(()=>cloud.login('example@example.invalid','x'),e=>/邮箱或密码/.test(e.message)&&!e.message.includes('private'));
});
test('missing remote with a baseline never uploads',async()=>{
 let written=false;
 const cloud={read:async()=>null,write:async()=>{written=true;}};
 await assert.rejects(()=>syncAccount({cloud,session,record:{data:empty(),baseline:empty()},confirmFirst:async()=>true,resolveConflict:async()=>null}),/历史缺失/);
 assert.equal(written,false);
});
test('cancelled first sync never reads or writes cloud',async()=>{
 let contacted=false;
 const result=await syncAccount({cloud:{read:async()=>{contacted=true;}},session,record:{data:empty(),baseline:null},confirmFirst:async()=>false});
 assert.equal(result,null);assert.equal(contacted,false);
});
test('unchanged cloud needs no write and commits a shared baseline',async()=>{
 const result=await syncAccount({cloud:{read:async()=>row,write:()=>assert.fail('unnecessary write')},session,record:{data:empty(),baseline:empty()}});
 assert.deepEqual(result.data,empty());assert.deepEqual(result.baseline,empty());assert.ok(result.lastSuccess);
});
