import test from 'node:test';
import assert from 'node:assert/strict';
import * as d from '../ui/domain.mjs';
const id='11111111111111111111111111111111';
test('exact decimals and v12 backup round trip seven digit ISO',()=>{
 const e=d.emptyExtra();d.upsertCredit(e,{Id:id,Title:'活动',Date:'2026-12-02',Points:'0.1234567890123456789012345678'});
 const record={data:{Protocol:1,Items:[],Series:[]},extra:e};const text=d.encodeFullBackup(record);
 assert.match(text,/"Points":0.1234567890123456789012345678/);assert.deepEqual(d.parseFullBackup(text),record);
 assert.equal(d.decimalAdd('0.1','0.2'),'0.3');
});
test('income, correction, deletion and formula protected cross year CSV',()=>{
 const e=d.emptyExtra();d.setBalance(e,'100');d.upsertExpense(e,{Id:id,Date:'2025-12-31',Amount:'30',Category:'餐饮',Note:' =1+1'});
 assert.equal(d.currentBalance(e),'70');d.upsertExpense(e,{Id:id,Date:'2026-01-01',Amount:'20',Category:'收入'});
 assert.equal(d.currentBalance(e),'120');assert.match(d.expenseCsv(e,['2025-12','2026-01']),/-20.00/);
 d.deleteExpense(e,id);assert.equal(d.currentBalance(e),'100');assert.throws(()=>d.setBalance(e,'1.001'));
});
test('task credits undo and task deletion preserve history',()=>{
 const e=d.emptyExtra(),t={Id:id,Title:'任务',Done:true,CreditPoints:'2',Date:null};
 d.applyTaskCredits(e,[],[t],'2026-12-02');assert.equal(e.Credits.length,1);
 d.applyTaskCredits(e,[t],[],'2026-12-02');assert.equal(e.Credits.length,1);
 d.applyTaskCredits(e,[t],[{...t,Done:false}],'2026-12-02');assert.equal(e.Credits.length,0);
});
test('cross midnight, countdown cap, finish guard and seven-digit ISO',()=>{
 const e=d.emptyExtra();d.startFocus(e,'学习',1,'2026-12-01T23:59:30.0000000+08:00');
 assert.throws(()=>d.finishFocus(e,'2026-12-02T00:00:00.0000000+08:00',true));
 d.addFocusTime(e,'2026-12-01T23:59:30.0000000+08:00',90);d.finishFocus(e,'2026-12-02T00:00:30.0000000+08:00',true);
 const r=d.studySummary(e.FocusHistory,'2026-12-01','2026-12-02');assert.deepEqual(r.SecondsByDay,{'2026-12-01':30,'2026-12-02':30});
 assert.equal(d.parseFullBackup(d.encodeFullBackup({data:{Protocol:1,Items:[],Series:[]},extra:e})).extra.FocusHistory[0].StartedAt,'2026-12-01T23:59:30.0000000+08:00');
});
test('malformed dates, duplicate IDs, excess precision rejected',()=>{
 const e=d.emptyExtra();assert.throws(()=>d.upsertExpense(e,{Id:id,Date:'2026-02-30',Amount:'1',Category:'其他'}));
 assert.throws(()=>d.upsertCredit(e,{Id:id,Title:'x',Date:'2026-12-02',Points:'0.00000000000000000000000000001'}));
 assert.throws(()=>d.parseFullBackup('{"Version":13,"Items":[]}'));
});
test('monthly summaries separate income, exact linked credits and zero months',()=>{
 const e=d.emptyExtra();d.upsertExpense(e,{Id:id,Date:'2026-12-02',Amount:'0.1',Category:'餐饮'});
 d.upsertExpense(e,{Id:'22222222222222222222222222222222',Date:'2026-12-02',Amount:'0.2',Category:'收入'});
 const s=d.expenseSummary(e,'2026-12','2026-12-02');assert.equal(s.Total,'0.1');assert.equal(s.Net,'-0.1');assert.equal(s.ByMeal['其他'],'0.1');
 d.upsertCredit(e,{Id:id,Title:'活动',Date:'2026-12-02',Points:'0.0000000000000000000000000001',SourceTaskId:id});
 const c=d.creditSummary(e,'2026-12');assert.equal(c.Total,'0.0000000000000000000000000001');assert.equal(Object.keys(c.ByMonth).length,6);assert.equal(c.ByMonth['2026-07'],'0');assert.equal(c.LinkedCount,1);
 assert.equal(Object.keys(d.creditSummary(e,'0001-01').ByMonth).length,1);
});
test('clock checkpoints use elapsed time; pause excludes sleeping and resume keeps slices',()=>{
 const e=d.emptyExtra(),c=d.createFocusClock();d.startFocus(e,'正向',0,'2026-12-02T10:00:00.0000000+08:00',true);
 c.resume('2026-12-02T10:00:00.0000000+08:00',1000);c.checkpoint(e,6000);c.pause(e,11000);assert.equal(d.focusedSeconds(e.ActiveFocus),10);
 c.pause(e,900000);assert.equal(d.focusedSeconds(e.ActiveFocus),10);c.resume('2026-12-02T10:20:00.0000000+08:00',900000);c.pause(e,905000);
 assert.equal(d.focusedSeconds(e.ActiveFocus),15);assert.equal(e.ActiveFocus.Slices.length,2);assert.equal(c.running,false);
});
test('negative balance parsed exactly and CSV escapes dangerous note',()=>{
 const e=d.emptyExtra();d.setBalance(e,'-999999999999.99');const record={data:{Protocol:1,Items:[],Series:[]},extra:e};
 assert.equal(d.parseFullBackup(d.encodeFullBackup(record)).extra.ExpenseBalanceBase,'-999999999999.99');
 d.upsertExpense(e,{Id:id,Date:'2026-12-02',Amount:'1.23',Category:'其他',Note:' \t=SUM(A1)"'});
 assert.match(d.expenseCsv(e,['2026-12']),/"' \t=SUM\(A1\)"""/);
});
test('ISO normalization rejects invalid fields and canonical import remaps linked IDs',async()=>{
 assert.equal(d.isoTime('2026-12-02T10:00:00.123Z'),'2026-12-02T10:00:00.1230000Z');
 for(const bad of ['2026-02-30T10:00:00.123Z','2026-12-02T24:00:00.000Z','2026-12-02T10:00:00.000+14:01'])assert.throws(()=>d.isoTime(bad));
 const template={Id:id,Title:'repeat',Date:'2026-12-02',Done:false,Tags:[]},series='33333333333333333333333333333333';
 const record={data:{Protocol:1,Items:[{...template,SeriesId:series}],Series:[{Id:series,Kind:'daily',NextIndex:1,Template:template}]},extra:d.emptyExtra()};
 d.upsertCredit(record.extra,{Id:'22222222222222222222222222222222',Title:'linked',Date:'2026-12-02',Points:'1',SourceTaskId:id});
 const canonical=await d.canonicalRecord(record);assert.notEqual(canonical.data.Items[0].Id,id);assert.equal(canonical.extra.Credits[0].SourceTaskId,canonical.data.Items[0].Id);assert.equal(record.data.Items[0].Id,id);
});
test('generated Date timestamps use local calendar day and offset',()=>{
 const old=process.env.TZ;process.env.TZ='Asia/Shanghai';
 try{
  const time=d.isoTime(new Date('2026-12-01T16:30:00.123Z'));
  assert.equal(time,'2026-12-02T00:30:00.1230000+08:00');
  const e=d.emptyExtra();d.startFocus(e,'本地凌晨',1,new Date('2026-12-01T16:30:00.123Z'));
  d.addFocusTime(e,new Date('2026-12-01T16:30:00.123Z'),60);d.finishFocus(e,new Date('2026-12-01T16:31:00.123Z'),true);
  assert.equal(d.studySummary(e.FocusHistory,'2026-12-02','2026-12-02').TotalSeconds,60);
  assert.equal(d.isoTime('2026-12-01T16:30:00.1230000Z'),'2026-12-01T16:30:00.1230000Z');
  assert.throws(()=>d.isoTime('2026-12-02T00:30:00.1230000+23:59'));
 }finally{if(old===undefined)delete process.env.TZ;else process.env.TZ=old;}
});
