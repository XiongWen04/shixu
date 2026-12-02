import test from 'node:test';
import assert from 'node:assert/strict';
import {JSDOM} from '../../web/node_modules/jsdom/lib/api.js';
import {mountFeatures} from '../ui/features.mjs';
test('feature navigation and safe credit rendering', async()=>{
 const dom=new JSDOM('<h1 id="page-title"></h1><main id="content"></main>');globalThis.document=dom.window.document;
 const record={data:{Items:[]},extra:{Expenses:[],Credits:[],FocusHistory:[],ActiveFocus:null,DailyGoalMinutes:0,ExpenseBalanceBase:null}};
 const api=mountFeatures({getRecord:()=>record,changeExtra:async fn=>fn(record.extra),bridge:async()=>({}),notify:()=>{},escapeHtml:s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('"','&quot;'),dayKey:()=> '2026-12-02'});
 for(const view of ['focus','stats','expenses','credits','appearance','widget','data'])assert.equal(api.render(view),true);
 assert.equal(api.render('today'),false);await api.pauseFocus();api.dispose();dom.window.close();
});
test('expense direction, meal visibility, CSV months and safe credit source',async()=>{
 const dom=new JSDOM('<h1 id="page-title"></h1><main id="content"></main>');globalThis.document=dom.window.document;globalThis.FormData=dom.window.FormData;
 const record={data:{Items:[]},extra:{Expenses:[],Credits:[],FocusHistory:[],ActiveFocus:null,DailyGoalMinutes:0,ExpenseBalanceBase:null}},calls=[],errors=[];
 const api=mountFeatures({getRecord:()=>record,changeExtra:async fn=>fn(record.extra),bridge:async(m,a)=>{calls.push([m,a]);return {};},notify:s=>errors.push(s),escapeHtml:s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('"','&quot;'),dayKey:()=> '2026-12-02'});
 const flush=()=>new Promise(r=>setTimeout(r,5));const click=s=>document.querySelector(s).click();const submit=()=>document.querySelector('dialog form').dispatchEvent(new dom.window.Event('submit',{bubbles:true,cancelable:true}));
 api.render('expenses');click('[data-action="add-expense"]');const category=document.querySelector('[name=Category]');category.value='收入';category.dispatchEvent(new dom.window.Event('change'));assert.equal(document.querySelector('#meal-field').hidden,true);document.querySelector('[name=Amount]').value='12.30';submit();await flush();assert.equal(record.extra.Expenses[0].Category,'收入');assert.equal(record.extra.Expenses[0].Meal,null);
 click('[data-action=csv]');submit();await flush();assert.ok(calls.some(([m,a])=>m==='exportFile'&&a.text.includes('12.30')));
 record.extra.Credits.push({Id:'abc',Title:'<img src=x onerror=x>',Date:'2026-12-02',Points:'2.5',SourceTaskId:'linked'});api.render('credits');assert.equal(document.querySelector('#content img'),null);assert.match(document.querySelector('#content').textContent,/来自待办/);assert.deepEqual(errors,[]);api.dispose();dom.window.close();
});
test('focus DOM starts pauses resumes and records early finish without task mutation',async()=>{
 const dom=new JSDOM('<h1 id="page-title"></h1><main id="content"></main>');globalThis.document=dom.window.document;globalThis.FormData=dom.window.FormData;
 const record={data:{Items:[]},extra:{Expenses:[],Credits:[],FocusHistory:[],ActiveFocus:null,DailyGoalMinutes:0,ExpenseBalanceBase:null}},errors=[];
 const api=mountFeatures({getRecord:()=>record,changeExtra:async fn=>fn(record.extra),bridge:async()=>({}),notify:s=>errors.push(s),escapeHtml:s=>String(s),dayKey:()=> '2026-12-02'});const flush=()=>new Promise(r=>setTimeout(r,5));
 api.render('focus');document.querySelector('[data-action=start]').click();document.querySelector('dialog form').dispatchEvent(new dom.window.Event('submit',{cancelable:true}));await flush();assert.ok(record.extra.ActiveFocus);document.querySelector('[data-action=pause]').click();await flush();assert.ok(document.querySelector('[data-action=resume]'));document.querySelector('[data-action=resume]').click();await flush();document.querySelector('[data-action=finish]').click();await flush();assert.equal(record.extra.ActiveFocus,null);assert.equal(record.extra.FocusHistory.length,1);assert.equal(record.extra.FocusHistory[0].Completed,false);assert.equal(record.data.Items.length,0);assert.deepEqual(errors,[]);api.dispose();dom.window.close();
});
test('checkpoint render keeps monotonic countdown and cross-midnight records filter by slices',async()=>{
 const dom=new JSDOM('<h1 id="page-title"></h1><main id="content"></main>');globalThis.document=dom.window.document;globalThis.FormData=dom.window.FormData;
 const oldPerformance=globalThis.performance,oldSetInterval=globalThis.setInterval,oldClearInterval=globalThis.clearInterval;let now=0,tick;globalThis.performance={now:()=>now};globalThis.setInterval=fn=>{tick=fn;return 1;};globalThis.clearInterval=()=>{};
 const record={data:{Items:[]},extra:{Expenses:[],Credits:[],FocusHistory:[],ActiveFocus:null,DailyGoalMinutes:0,ExpenseBalanceBase:null}},errors=[];
 const api=mountFeatures({getRecord:()=>record,changeExtra:async fn=>fn(record.extra),bridge:async()=>({}),notify:s=>errors.push(s),escapeHtml:s=>String(s),dayKey:()=> '2026-12-02'});const flush=()=>new Promise(r=>setTimeout(r,5));
 try{api.render('focus');document.querySelector('[data-action=start]').click();document.querySelector('dialog form').dispatchEvent(new dom.window.Event('submit',{cancelable:true}));await flush();now=16000;tick();await flush();assert.equal(document.querySelector('#focus-clock').textContent,'24:44');api.render('focus');assert.equal(document.querySelector('#focus-clock').textContent,'24:44');now=20000;await api.pauseFocus();assert.equal(record.extra.ActiveFocus.Slices.length,1);assert.equal(record.extra.ActiveFocus.Slices[0].Seconds,20);
 record.extra.FocusHistory.push({Id:'night',Title:'跨夜学习',StartedAt:'2026-12-01T23:59:00.0000000+08:00',EndedAt:'2026-12-02T00:01:00.0000000+08:00',Completed:false,TargetSeconds:600,Slices:[{StartedAt:'2026-12-01T23:59:00.0000000+08:00',Seconds:120}]});api.render('stats');const start=document.querySelector('[name=stats-start]');start.value='2026-12-02';start.dispatchEvent(new dom.window.Event('change'));await flush();assert.match(document.querySelector('#filtered-history').textContent,/跨夜学习/);document.querySelector('#history-filter').value='无匹配';document.querySelector('#history-filter').dispatchEvent(new dom.window.Event('input'));assert.doesNotMatch(document.querySelector('#filtered-history').textContent,/跨夜学习/);assert.deepEqual(errors,[]);
 }finally{api.dispose();globalThis.performance=oldPerformance;globalThis.setInterval=oldSetInterval;globalThis.clearInterval=oldClearInterval;dom.window.close();}
});
test('natural period report compares same elapsed days and excludes future study',async()=>{
 const dom=new JSDOM('<h1 id="page-title"></h1><main id="content"></main>');globalThis.document=dom.window.document;globalThis.FormData=dom.window.FormData;
 const session=(id,date,seconds,title=id)=>({Id:id,Title:title,StartedAt:date+'T10:00:00.0000000+08:00',EndedAt:date+'T11:00:00.0000000+08:00',TargetSeconds:0,Completed:true,Slices:[{StartedAt:date+'T10:00:00.0000000+08:00',Seconds:seconds}]});
 const active=session('active','2026-12-02',120,'当前学习');delete active.EndedAt;active.Completed=false;
 const record={data:{Items:[]},extra:{Expenses:[{Date:'2026-12-02',Category:'收入',Amount:'20.00'},{Date:'2026-12-02',Category:'其他',Amount:'30.50'}],Credits:[],FocusHistory:[session('prior','2026-11-23',60),session('prior-late','2026-11-26',600),session('current','2026-11-30',60),session('future','2026-12-03',600)],ActiveFocus:active,DailyGoalMinutes:0,ExpenseBalanceBase:null}};
 const api=mountFeatures({getRecord:()=>record,changeExtra:async fn=>fn(record.extra),bridge:async()=>({}),notify:()=>{},escapeHtml:s=>String(s),dayKey:()=> '2026-12-02'});
 try{api.render('stats');document.querySelector('[data-action=week]').click();const report=document.querySelector('.period-report');assert.ok(report);assert.match(report.textContent,/统计至 2026-12-02/);assert.match(report.querySelector('.period-comparison').textContent,/比上周同期增加 02:00 · 对比 2026-11-23 — 2026-11-25/);assert.match(report.textContent,/03:00/);assert.match(report.textContent,/66.7%/);assert.match(report.textContent,/学习最多的一天：2026-12-02 · 02:00/);assert.doesNotMatch(report.textContent,/future|prior-late/);report.remove();api.render('expenses');assert.match(document.querySelector('.metric-grid').textContent,/今日净支出¥ 10\.50/);assert.ok(document.querySelector('svg.expense-chart polyline'));assert.ok(document.querySelector('.category-chart circle[stroke-dasharray]'));assert.equal(document.querySelectorAll('.meal-chart svg').length,4);assert.doesNotMatch(document.querySelector('svg.expense-chart').outerHTML,/NaN|Infinity/);assert.match(document.querySelector('.category-chart').textContent,/30\.50/);
 }finally{api.dispose();dom.window.close();}
});
