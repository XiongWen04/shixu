import {empty,clone,validate} from './core.mjs';
let dbPromise;
export function openStore(){
 return dbPromise??=new Promise((resolve,reject)=>{
  const req=indexedDB.open('shixu-web',1);
  req.onupgradeneeded=()=>{req.result.createObjectStore('accounts');};
  req.onsuccess=()=>resolve(req.result);
  req.onerror=()=>reject(new Error('无法打开本机存储。请允许浏览器保存网站数据。'));
  req.onblocked=()=>reject(new Error('请关闭其他拾序网页后重试。'));
 });
}
function check(record){validate(record.data);if(record.baseline)validate(record.baseline);if(!Number.isInteger(record.revision)||record.revision<0)throw new Error('本机存储版本无效，请保留浏览器数据以便恢复。');return record;}
export async function readRecord(key){
 const db=await openStore();return new Promise((resolve,reject)=>{
  const store=db.transaction('accounts').objectStore('accounts'),req=store.get(key);
  req.onsuccess=()=>{try{
   if(req.result){resolve(check(req.result));return;}
   const backup=store.get(key+':backup');backup.onsuccess=()=>backup.result?reject(new Error('本机记录缺失但存在备份，请保留浏览器数据以便恢复。')):resolve({data:empty(),baseline:null,lastSuccess:null,revision:0});backup.onerror=()=>reject(new Error('读取本机备份失败。'));
  }catch(e){reject(e);}};
  req.onerror=()=>reject(new Error('读取本机待办失败，请保留浏览器数据。'));
 });
}
export async function saveRecord(key,record,expectedRevision){
 check(record);const db=await openStore();return new Promise((resolve,reject)=>{
  const tx=db.transaction('accounts','readwrite'),store=tx.objectStore('accounts');let reason,saved;
  const req=store.get(key);
  req.onsuccess=()=>{
   const prior=req.result;
   if((prior?.revision??0)!==expectedRevision){reason=new Error('另一标签页已修改待办，已保留最新数据。请重新操作。');tx.abort();return;}
   saved={...clone(record),revision:expectedRevision+1};
   if(prior)store.put(prior,key+':backup');
   store.put(saved,key);
  };
  tx.oncomplete=()=>{const channel=new BroadcastChannel('shixu-changes');channel.postMessage(key);channel.close();resolve(saved);};
  tx.onerror=tx.onabort=()=>reject(reason??new Error('保存失败，可能是浏览器存储空间不足。原数据已保留，请导出备份。'));
 });
}
export function accountKey(cloud,session){return session?new URL(cloud.url).host+':'+session.user.id:'local';}
