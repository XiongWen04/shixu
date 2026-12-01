import 'fake-indexeddb/auto';
import test from 'node:test';
import assert from 'node:assert/strict';
import {readRecord,saveRecord,openStore,accountKey} from '../storage.mjs';
const task={Id:'0123456789abcdef0123456789abcdef',Title:'虚构事务检查',Date:null,Note:'',Tags:[],Done:false,CreatedUtc:null};
test('stores local data and baseline atomically and rejects stale tab writes',async()=>{
 const key='transaction-check',first=await readRecord(key);const changed=structuredClone(first);changed.data.Items.push(task);changed.baseline=structuredClone(changed.data);
 const saved=await saveRecord(key,changed,0);assert.equal(saved.revision,1);
 await assert.rejects(()=>saveRecord(key,first,0),/标签页/);
 const loaded=await readRecord(key);assert.equal(loaded.data.Items[0].Title,'虚构事务检查');assert.deepEqual(loaded.data,loaded.baseline);
});
test('account isolation and previous snapshot preservation',async()=>{
 const first=await readRecord('account-a');first.data.Items.push(task);const saved=await saveRecord('account-a',first,0);
 assert.equal((await readRecord('account-b')).data.Items.length,0);assert.equal((await readRecord('local')).data.Items.length,0);
 const next=structuredClone(saved);next.data.Items[0].Done=true;await saveRecord('account-a',next,1);
 const backup=await readRecord('account-a:backup');assert.equal(backup.data.Items[0].Done,false);
 assert.notEqual(accountKey({url:'https://a.supabase.co'},{user:{id:'u'}}),accountKey({url:'https://b.supabase.co'},{user:{id:'u'}}));
});
test('invalid data never replaces previously saved data',async()=>{
 const original=await readRecord('invalid-check'),saved=await saveRecord('invalid-check',original,0);
 const bad=structuredClone(saved);bad.data.Items.push({...task,Date:'2026-02-30'});
 await assert.rejects(()=>saveRecord('invalid-check',bad,1));assert.equal((await readRecord('invalid-check')).revision,1);
});
test('missing primary with a backup refuses to silently initialize empty data',async()=>{
 const original=await readRecord('missing-check');const first=await saveRecord('missing-check',original,0);await saveRecord('missing-check',first,1);
 const db=await openStore();await new Promise((resolve,reject)=>{const tx=db.transaction('accounts','readwrite');tx.objectStore('accounts').delete('missing-check');tx.oncomplete=resolve;tx.onerror=reject;});
 await assert.rejects(()=>readRecord('missing-check'),/备份/);
});
