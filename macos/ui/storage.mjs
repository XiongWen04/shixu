import {empty,clone,validate,dayKey} from './core.mjs';
import {emptyExtra,validateExtra,applyTaskCredits} from './domain.mjs';
import {bridge} from './native.mjs';
export async function openStore(){await bridge('getSettings');}
function check(record){
 validate(record.data);if(record.baseline)validate(record.baseline);
 record.extra??=emptyExtra();validateExtra(record.extra);
 if(!Number.isSafeInteger(record.revision)||record.revision<0)throw new Error('本机数据版本无效，请保留文件以便恢复。');
 return record;
}
export async function readRecord(key){
 const record=await bridge('loadRecord',{key});
 return record?check(record):{data:empty(),extra:emptyExtra(),baseline:null,lastSuccess:null,revision:0};
}
export async function saveRecord(key,record,expectedRevision){
 const next=check(clone(record)),prior=await readRecord(key);
 if(prior.revision!==expectedRevision)throw new Error('其他窗口已修改数据，请重新操作。');
 if(!next.imported)applyTaskCredits(next.extra,prior.data.Items,next.data.Items,dayKey());
 delete next.imported;validateExtra(next.extra);
 const saved=check(await bridge('saveRecord',{key,record:next,expectedRevision}));
 return saved;
}
export function accountKey(cloud,session){return session?new URL(cloud.url).host+':'+session.user.id:'local';}
