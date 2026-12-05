import {clone,empty,uid,validate,encodePayload,canonical,expand,addDays,dayKey,stopRepeating} from './core.mjs';
import {Cloud,syncAccount} from './api.mjs';
import {openStore,readRecord,saveRecord,accountKey} from './storage.mjs';
import {bridge} from './native.mjs';
import {mountFeatures} from './features.mjs';
import {emptyExtra,validateExtra,canonicalRecord} from './domain.mjs';
const $=id=>document.getElementById(id);
const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const paths={today:'M4 5h16v15H4z M8 3v4 M16 3v4 M4 10h16',calendar:'M3 5h18v16H3z M7 3v4 M17 3v4 M3 10h18 M7 14h2 M13 14h2 M7 18h2',list:'M9 6h12 M9 12h12 M9 18h12 M3 6h1 M3 12h1 M3 18h1',settings:'M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8 M10 3h4l1 3 3 1 3 3v4l-3 1-1 3-3 3h-4l-1-3-3-1-3-3v-4l3-1 1-3z',sync:'M20 8a8 8 0 0 0-14-3L3 8 M3 3v5h5 M4 16a8 8 0 0 0 14 3l3-3 M21 21v-5h-5',plus:'M12 5v14 M5 12h14'};
const icon=name=>`<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${paths[name]??paths.list}"/></svg>`;
document.querySelectorAll('[data-icon]').forEach(el=>{el.innerHTML=icon(el.dataset.icon);});
let cloud,session=null,remember=false,record,key='local',view='today',selected=dayKey(),month=selected.slice(0,7),busy=false,editing=null,query='',tag='',completion='all',deleted=null;
let toastTimer,configError='',storageReady=false,editingRevision=0;
const channel=new BroadcastChannel('shixu-changes');
const features=mountFeatures({getRecord:()=>record,changeExtra,bridge:featureBridge,notify:toast,escapeHtml:esc,dayKey});
async function featureBridge(method,args={}){
 if(method!=='replaceRecord')return bridge(method,args);
 await idle();if(record.extra.ActiveFocus)throw new Error('请先结束当前学习，再导入完整备份。');
 busy=true;displayStatus();
 try{const imported=await canonicalRecord(args.record);record=await saveRecord(key,{...record,...imported,baseline:null,lastSuccess:null,imported:true},record.revision);deleted=null;render();return true;}
 finally{busy=false;displayStatus();}
}
async function idle(){const deadline=Date.now()+25000;while(busy){if(Date.now()>deadline)throw new Error('操作尚未完成，请稍后重试。');await new Promise(resolve=>setTimeout(resolve,50));}}
async function changeExtra(change){
 await idle();if(!record)throw new Error('请先登录或选择本地使用。');busy=true;displayStatus();
 try{const next=clone(record);next.extra??=emptyExtra();await change(next.extra);validateExtra(next.extra);record=await saveRecord(key,next,record.revision);render();return true;}
 finally{busy=false;displayStatus();}
}
function toast(text){$('toast').textContent=text;$('toast').hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,3500);}
function choose(title,text,options=[['确定',true,'primary']]){
 const dialog=$('message-dialog');$('message-title').textContent=title;$('message-text').textContent=text;$('message-actions').replaceChildren();
 return new Promise(resolve=>{
  let finished=false;const finish=value=>{if(finished)return;finished=true;dialog.close();resolve(value);};
  options.forEach(([label,value,style='outline'])=>{const button=document.createElement('button');button.textContent=label;button.className=style;button.onclick=()=>finish(value);$('message-actions').append(button);});
  dialog.oncancel=e=>{e.preventDefault();finish(null);};dialog.showModal();
 });
}
async function report(error){await choose('操作未完成',error.message||'操作失败，已保存的数据仍然保留。');}
async function storedSession(){const saved=await bridge('loadLogin');if(saved)return saved;try{return JSON.parse(sessionStorage.getItem('shixu-login')||'null');}catch{return null;}}
async function persistSession(){
 localStorage.removeItem('shixu-login');sessionStorage.removeItem('shixu-login');
 if(session&&remember)await bridge('saveLogin',{value:{url:cloud.url,remember:true,session}});
 else{await bridge('clearLogin');if(session)sessionStorage.setItem('shixu-login',JSON.stringify({url:cloud.url,remember:false,session}));}
}
function displayStatus(){
 $('sync-status').textContent=session?(record?.lastSuccess?'已保存在本机 · 上次同步 '+new Date(record.lastSuccess).toLocaleString('zh-CN',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit'}):'已保存在本机 · 点击同步待办，获取其他设备的数据'):'本地使用 · 待办只保存在这台 Mac';
 $('sync-label').textContent=busy?'正在同步…':'同步待办';$('sync-button').disabled=busy;
 $('offline-state').textContent=navigator.onLine?'本机保存 · 手动同步':'当前离线 · 本机仍可使用';
 $('add-button').disabled=busy;
 document.querySelectorAll('[data-toggle]').forEach(box=>{box.disabled=busy;});
}
async function enter(nextSession){
 const nextKey=accountKey(cloud,nextSession);const loaded=await readRecord(nextKey);
 const expanded=clone(loaded);await expand(expanded.data,addDays(dayKey(),62)||'9999-12-31');
 const next=encodePayload(expanded.data)!==encodePayload(loaded.data)?await saveRecord(nextKey,expanded,loaded.revision):loaded;
 session=nextSession;key=nextKey;record=next;deleted=null;
 $('login').hidden=true;$('workspace').hidden=false;
 $('account-label').textContent=session?session.user.email.split('@')[0]:'本地使用';$('account-hint').textContent=session?'已登录 · 手动同步':'数据保存在这台 Mac';render();
 navigator.storage?.persist?.().catch(()=>{});
}
async function mutate(change){
 if(busy)return;busy=true;displayStatus();
 try{const next=clone(record);await change(next.data);next.data=await canonical(next.data);validate(next.data);record=await saveRecord(key,next,record.revision);render();return true;}
 catch(e){if(e.message.includes('标签页')){record=await readRecord(key);render();}throw e;}
 finally{busy=false;displayStatus();}
}
function tasksFor(date){return record.data.Items.filter(i=>i.Date===date).sort(taskSort);}
function taskSort(a,b){return Number(a.Done)-Number(b.Done)||Number(!!b.Important)-Number(!!a.Important)||(a.Time??'99:99').localeCompare(b.Time??'99:99')||(a.CreatedUtc??'').localeCompare(b.CreatedUtc??'');}
function taskRows(items){
 if(!items.length)return '<div class="empty"><strong>这里还没有待办</strong>点击“添加待办”，安排一件小事。</div>';
 return '<div class="task-list">'+items.map(i=>`<article class="task-row ${i.Done?'done':''}"><input type="checkbox" data-toggle="${esc(i.Id)}" aria-label="${i.Done?'撤销完成':'完成'}：${esc(i.Title)}" ${i.Done?'checked':''} ${busy?'disabled':''}><div class="task-copy"><button class="task-title" data-edit="${esc(i.Id)}">${i.Important?'<span class="star" aria-label="重要">★</span> ':''}${esc(i.Title)}</button><div class="task-meta">${view==='all'&&i.Date?`<span>${esc(i.Date)}</span>`:''}${i.Location?`<span>${esc(i.Location)}</span>`:''}${i.SeriesId?'<span>↻ 重复待办</span>':''}${i.Tags.map(t=>`<span class="tag">${esc(t)}</span>`).join('')}${i.CreditPoints?`<span>综测 ${esc(i.CreditPoints)} 分</span>`:''}</div></div><div class="task-tools"><span class="task-time">${esc(i.Time)}</span><button class="icon-button" data-edit="${esc(i.Id)}" aria-label="编辑：${esc(i.Title)}">···</button></div></article>`).join('')+'</div>';
}
function section(title,items){return `<section><div class="section-heading"><h2>${esc(title)}</h2><span class="muted">${items.length} 项</span></div>${taskRows(items)}</section>`;}
function groupedRows(items){
 const groups=new Map();
 for(const item of items){const group=item.SeriesId?'rule:'+item.SeriesId:!item.Date?'item:'+item.Id:'same:'+JSON.stringify([item.Title,item.Time??'',item.Location??'',item.Note??'',!!item.Reminder,[...item.Tags].sort((a,b)=>a.localeCompare(b))]);if(!groups.has(group))groups.set(group,[]);groups.get(group).push(item);}
 return [...groups.values()].map(group=>group.length===1?taskRows(group):`<details class="task-group" ${query?'open':''}><summary>${esc(group[0].Title)} <span class="muted">· ${group.length} 次</span></summary>${taskRows(group)}</details>`).join('')||taskRows([]);
}
function monthCells(ym,mini=false){
 const first=ym+'-01',d=new Date(first+'T12:00:00Z'),offset=(d.getUTCDay()+6)%7;
 const start=addDays(first,-offset);if(!start)return '';
 const today=dayKey();let html='';
 for(let n=0;n<42;n++){
  const date=addDays(start,n);if(!date)continue;const items=tasksFor(date),classes=['day',date.slice(0,7)!==ym?'other':'',date===selected?'selected':'',date===today?'is-today':''].join(' ');
  html+=`<button class="${classes}" data-day="${date}" aria-label="${date}，${items.length}项待办" ${date===selected?'aria-pressed="true"':''}><span class="day-number">${Number(date.slice(8))}</span>${mini?'':items.slice(0,2).map(i=>`<span class="day-preview ${i.Done?'completed':''}">${esc(i.Title)}</span>`).join('')+(items.length>2?`<span class="day-more">另有 ${items.length-2} 项</span>`:'')}</button>`;
 }
 return html;
}
const weekdays='<div class="weekdays">'+['一','二','三','四','五','六','日'].map(d=>'<span>'+d+'</span>').join('')+'</div>';
function monthLabel(ym){return `${Number(ym.slice(0,4))} 年 ${Number(ym.slice(5))} 月`;}
function renderContent(){
 if(features.render(view))return;
 const today=dayKey();
 if(view==='today'){
  const tasks=tasksFor(today),done=tasks.filter(i=>i.Done).length,overdue=record.data.Items.filter(i=>!i.Done&&i.Date&&i.Date<today).sort((a,b)=>a.Date.localeCompare(b.Date)||taskSort(a,b)),undated=record.data.Items.filter(i=>!i.Date&&!i.Done).sort(taskSort);
  $('content').innerHTML=`<div class="today-layout"><div><div class="summary"><div><span>今日待办</span><strong>${tasks.length}</strong></div><div><span>已完成</span><strong>${done}</strong></div><div><span>待完成</span><strong>${tasks.length-done}</strong></div><p class="summary-note">留一点从容给今天。</p></div>${overdue.length?section('逾期待办',overdue):''}${section('今天的安排',tasks.filter(i=>!i.Done))}${tasks.some(i=>i.Done)?section('已完成',tasks.filter(i=>i.Done)):''}${undated.length?section('还没有安排日期',undated):''}</div><aside class="today-aside"><div class="mini-panel"><h2>${monthLabel(today.slice(0,7))}</h2>${weekdays}<div class="month-grid mini-grid">${monthCells(today.slice(0,7),true)}</div></div><div class="quiet-card"><img src="assets/logo.png" alt=""><h3>慢慢来，也在向前。</h3><p>完成一件小事，<br>就是今天的一点收获。</p></div></aside></div>`;
 }else if(view==='calendar'){
  const count=tasksFor(selected),date=new Date(selected+'T12:00:00');
  $('content').innerHTML=`<div class="calendar-toolbar"><div class="month-switch"><button class="icon-button" data-month="-1" aria-label="上个月">‹</button><h2>${monthLabel(month)}</h2><button class="icon-button" data-month="1" aria-label="下个月">›</button></div><button class="outline" id="jump-today">回到今天</button></div><div class="calendar-layout"><section class="full-calendar" aria-label="整月日历">${weekdays}<div class="month-grid full-grid">${monthCells(month)}</div></section><section class="day-detail"><h2>${Number(selected.slice(5,7))} 月 ${Number(selected.slice(8))} 日 <span class="muted small">${date.toLocaleDateString('zh-CN',{weekday:'long'})}</span></h2><p class="muted">${count.length} 项待办 · ${count.filter(i=>i.Done).length} 项完成</p>${taskRows(count)}<button id="day-add" class="primary">${icon('plus')}添加待办</button></section></div>`;
 }else{
  const lower=query.trim().toLocaleLowerCase(),items=record.data.Items.filter(i=>(completion==='all'||i.Done===(completion==='done'))&&(!tag||i.Tags.includes(tag))&&(!lower||[i.Title,i.Note,i.Location,...i.Tags].some(t=>String(t??'').toLocaleLowerCase().includes(lower)))).sort((a,b)=>(a.Date??'9999').localeCompare(b.Date??'9999')||taskSort(a,b));
  $('content').innerHTML=`<div class="filter-bar"><input id="search" type="search" aria-label="搜索待办" placeholder="搜索标题、地点、备注或标签" value="${esc(query)}"><select id="tag-filter" aria-label="按标签筛选"><option value="">全部标签</option>${[...new Set(record.data.Items.flatMap(i=>i.Tags))].sort().map(t=>`<option ${tag===t?'selected':''}>${esc(t)}</option>`).join('')}</select><select id="completion-filter" aria-label="按完成状态筛选"><option value="all" ${completion==='all'?'selected':''}>全部状态</option><option value="pending" ${completion==='pending'?'selected':''}>未完成</option><option value="done" ${completion==='done'?'selected':''}>已完成</option></select></div><div class="section-heading"><h2>全部待办</h2><span class="muted">${items.length} 项${deleted?' · <button id="undo-delete" class="outline">撤销删除</button>':''}</span></div>${groupedRows(items)}`;
 }
 bindContent();
}
function render(){
 const titles={today:'今天',all:'全部待办',calendar:'月历',focus:'学习',stats:'学习统计',expenses:'记账',credits:'综测加分',appearance:'外观',widget:'桌面组件',data:'数据与备份'};$('page-title').textContent=titles[view]??'拾序';
 $('add-button').hidden=!['today','all','calendar'].includes(view);
 $('date-caption').textContent=new Date().toLocaleDateString('zh-CN',{year:'numeric',month:'long',day:'numeric',weekday:'long'});
 document.querySelectorAll('[data-view]').forEach(b=>{b.classList.toggle('active',b.dataset.view===view);b.setAttribute('aria-current',b.dataset.view===view?'page':'false');});displayStatus();renderContent();
 bridge('setWidgetData',{items:window.widgetSnapshot?.()??[]}).catch(error=>toast(error.message));
}
function bindContent(){
 $('content').querySelectorAll('[data-edit]').forEach(b=>{b.onclick=()=>openEditor(b.dataset.edit);b.closest('.task-row')?.addEventListener('dblclick',()=>openEditor(b.dataset.edit));});
 $('content').querySelectorAll('[data-toggle]').forEach(b=>b.onchange=async()=>{try{await mutate(d=>{const i=d.Items.find(i=>i.Id===b.dataset.toggle);i.Done=b.checked;});}catch(e){render();report(e);}});
 $('content').querySelectorAll('[data-day]').forEach(b=>b.onclick=()=>{selected=b.dataset.day;month=selected.slice(0,7);view='calendar';render();});
 $('content').querySelectorAll('[data-month]').forEach(b=>b.onclick=()=>{const d=new Date(month+'-01T12:00:00Z');d.setUTCMonth(d.getUTCMonth()+Number(b.dataset.month));if(d.getUTCFullYear()<1||d.getUTCFullYear()>9999)return;month=d.toISOString().slice(0,7);selected=month+'-01';renderContent();});
 if($('jump-today'))$('jump-today').onclick=()=>{selected=dayKey();month=selected.slice(0,7);renderContent();};
 if($('day-add'))$('day-add').onclick=()=>openEditor();
 if($('search'))$('search').oninput=e=>{const cursor=e.target.selectionStart;query=e.target.value;renderContent();$('search').focus();$('search').setSelectionRange(cursor,cursor);};
 if($('tag-filter'))$('tag-filter').onchange=e=>{tag=e.target.value;renderContent();};
 if($('completion-filter'))$('completion-filter').onchange=e=>{completion=e.target.value;renderContent();};
 if($('undo-delete'))$('undo-delete').onclick=async()=>{try{if(await mutate(d=>d.Items.push(clone(deleted)))){deleted=null;render();toast('已撤销删除');}}catch(e){report(e);}};
}
function openEditor(id){
 if(busy)return;editing=id?clone(record.data.Items.find(i=>i.Id===id)):null;
 editingRevision=record.revision;
 if(id&&!editing)return;
 const i=editing??{Title:'',Date:view==='calendar'?selected:dayKey(),Tags:[],Note:''};
 $('editor-form').reset();$('editor-title').textContent=editing?'编辑待办':'添加待办';
 for(const [field,property]of [['title','Title'],['date','Date'],['time','Time'],['location','Location'],['note','Note']])$('task-'+field).value=i[property]??'';
 $('task-tags').value=i.Tags.join('，');$('task-important').checked=!!i.Important;$('task-reminder').checked=!!i.Reminder;
 const rule=record.data.Series.find(r=>r.Id===i.SeriesId);$('task-repeat').value=rule?.Kind??'';$('task-repeat').disabled=!!i.SeriesId;
 $('repeat-hint').textContent=i.SeriesId?'编辑只影响这一次待办。需要停止后续重复时，请使用下方“停止重复”。':'到点提醒需要拾序保持运行。';
 $('delete-task').hidden=!editing;$('credit-field').hidden=false;$('task-credit').value=i.CreditPoints??'0';
 document.getElementById('stop-repeat')?.remove();
 if(i.SeriesId){const b=document.createElement('button');b.id='stop-repeat';b.type='button';b.className='danger';b.textContent='停止重复';b.onclick=async()=>{
  const yes=await choose('停止重复','保留当次及更早任务，移除后续未完成任务；已完成记录保留。',[['取消',false],['停止重复',true,'primary']]);if(!yes)return;
  try{if(await mutate(d=>{ensureEditorCurrent();stopRepeating(d,clone(editing));})){$('editor').close();toast('已停止后续重复');}}catch(e){report(e);}
 };$('delete-task').after(b);}
 $('editor').showModal();
}
$('editor-form').onsubmit=async e=>{
 e.preventDefault();if(busy)return;$('save-task').disabled=true;
 try{
  const i={...(editing??{Id:uid(),Done:false,CreatedUtc:new Date().toISOString()}),Title:$('task-title').value.trim(),Date:$('task-date').value||null,Note:$('task-note').value,Tags:[...new Map($('task-tags').value.split(/[,，;；]/).map(t=>t.trim()).filter(Boolean).map(t=>[t.toLowerCase(),t])).values()]};
  for(const [field,prop]of [['time','Time'],['location','Location']]){const value=$('task-'+field).value.trim();if(value)i[prop]=value;else delete i[prop];}
  for(const [field,prop]of [['important','Important'],['reminder','Reminder']]){if($('task-'+field).checked)i[prop]=true;else delete i[prop];}
  if(!$('credit-field').hidden)i.CreditPoints=$('task-credit').value;
  delete i.NotifiedFor;const kind=$('task-repeat').value;
  if(await mutate(async d=>{
   ensureEditorCurrent();
   if(editing){const n=d.Items.findIndex(x=>x.Id===editing.Id);if(n<0)throw new Error('这条待办已变化，请重新打开编辑。');d.Items.splice(n,1);}
   if(!i.SeriesId&&kind){if(!i.Date)throw new Error('重复任务需要指定日期。');const template=clone(i);template.Done=false;delete template.SeriesId;const r={Id:uid(),Kind:kind,Template:template,NextIndex:1};d.Series.push(r);i.SeriesId=r.Id;}
   d.Items.push(i);validate(d);await expand(d,addDays(dayKey(),62)||'9999-12-31');
  })){$('editor').close();toast('已保存到本机');}
 }catch(error){report(error);}finally{$('save-task').disabled=false;}
};
$('delete-task').onclick=async()=>{
 if(!editing||busy)return;
 const confirmed=await choose('删除待办',`删除“${editing.Title}”？\n删除会在下次手动同步时传到其他设备。`,[['取消',false],['删除',true,'danger']]);if(!confirmed)return;
 try{const prior=clone(editing);if(await mutate(d=>{ensureEditorCurrent();d.Items=d.Items.filter(i=>i.Id!==prior.Id);})){deleted=prior;$('editor').close();toast('已删除，可在全部待办中撤销');render();}}catch(e){report(e);}
};
function ensureEditorCurrent(){if(editingRevision!==record.revision)throw new Error('其他标签页已修改待办，请关闭编辑窗口并重新打开。本次编辑尚未保存。');}
document.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>$(b.dataset.close).close());
document.querySelectorAll('[data-view]').forEach(b=>b.onclick=()=>{view=b.dataset.view;render();});
$('add-button').onclick=()=>openEditor();
async function ensureSession(){
 if(!session)throw new Error('请先登录，再同步待办。');
 if(session.expires_at<=Date.now()/1000+60){const priorId=session.user.id,next=await cloud.refresh(session.refresh_token);if(next.user.id!==priorId)throw new Error('刷新账号发生变化，请重新登录。');session=next;await persistSession();}
}
$('sync-button').onclick=async()=>{
 if(busy)return;
 if(!session){const login=await choose('当前为本地使用','登录后可使用账号同步。此处的本地待办会继续保留，不会自动混入账号数据。',[['继续本地使用',false],['去登录',true,'primary']]);if(login)try{await showLogin();}catch(error){await report(error);}return;}
 busy=true;displayStatus();
 try{
  if(!navigator.locks)throw new Error('当前系统不支持安全同步锁，请更新 macOS。');
  await navigator.locks.request('shixu-sync-'+key,{ifAvailable:true},async lock=>{
   if(!lock)throw new Error('另一个标签页正在同步，请稍后重试。');
   await ensureSession();
   const result=await syncAccount({cloud,session,record:clone(record),confirmFirst:()=>choose('首次同步待办',`将把这台 Mac的账号待办与 ${session.user.email} 的云端待办合并，包含完成状态、重复规则与后续删除。\n\n学习与账单不会上传。`,[['取消',false],['开始同步',true,'primary']]),resolveConflict:()=>choose('处理同步冲突','同一条待办或重复规则在两端都有修改。请选择冲突记录的来源，其他记录仍会正常合并。',[['取消',null],['采用本机','local'],['采用云端','remote','primary']])});
   if(!result){toast('已取消同步');return;}
   record=await saveRecord(key,result,record.revision);deleted=null;render();toast('同步成功，待办已保存到云端和本机');
  });
 }catch(error){try{record=await readRecord(key);}catch{}render();await report(error);}finally{busy=false;displayStatus();}
};
function showSettings(){if(busy)return;$('settings-account').textContent=session?'当前账号：'+session.user.email:'当前为本地使用，未连接服务器。';$('switch-account').textContent=session?'退出登录':'切换到登录页';$('settings').showModal();}
$('settings-open').onclick=showSettings;$('account-open').onclick=showSettings;
$('export-button').onclick=()=>{
 bridge('exportFile',{name:'拾序-待办备份-'+dayKey()+'.json',text:encodePayload(record.data)}).then(saved=>{if(saved)toast('已导出待办备份');}).catch(report);
};
async function showLogin(){
 if(record)await features.pauseFocus();
 for(const d of document.querySelectorAll('dialog[open]'))d.close();
 $('workspace').hidden=true;$('login').hidden=false;$('password').value='';$('login-message').textContent=configError||'';
}
$('switch-account').onclick=async()=>{
 if(busy)return;const yes=await choose(session?'退出登录':'返回登录页','这台 Mac已保存的待办会继续保留；不同账号与本地使用模式分别保存。',[['取消',false],['继续',true,'primary']]);if(!yes)return;
 try{await features.pauseFocus();}catch(error){await report(error);return;}
 const old=session;session=null;await persistSession();if(old)cloud.logout(old);await showLogin();
};
$('login-form').onsubmit=async e=>{
 e.preventDefault();if(busy)return;busy=true;$('login-submit').disabled=$('local-use').disabled=true;$('login-message').textContent='正在登录…';
 try{
 if(!cloud)throw new Error(configError||'同步服务尚未配置。');
  const next=await cloud.login($('email').value.trim(),$('password').value);remember=$('remember').checked;await enter(next);await persistSession();$('password').value='';
 }catch(error){if(!$('workspace').hidden)await report(error);else $('login-message').textContent=error.message;}finally{busy=false;$('login-submit').disabled=!cloud||!storageReady;$('local-use').disabled=!storageReady;if(record)displayStatus();}
};
$('local-use').onclick=async()=>{if(busy)return;try{await enter(null);session=null;await persistSession();}catch(error){if(!$('workspace').hidden)await report(error);else $('login-message').textContent=error.message;}};
channel.onmessage=async e=>{if(e.data===key&&!busy&&record){try{record=await readRecord(key);if(!$('workspace').hidden)render();}catch(error){report(error);}}};
window.addEventListener('online',displayStatus);window.addEventListener('offline',displayStatus);
document.addEventListener('keydown',e=>{if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='n'&&!$('workspace').hidden&&!document.querySelector('dialog[open]')){e.preventDefault();openEditor();}});
async function start(){
 $('login-submit').disabled=$('local-use').disabled=true;
 try{await openStore();storageReady=true;$('local-use').disabled=false;}catch(error){$('login-message').textContent=error.message;return;}
 try{const response=await fetch('./config.json',{cache:'no-store'});if(!response.ok)throw new Error();cloud=new Cloud(await response.json());}
 catch{configError='同步服务尚未配置，可以先选择本地使用。';}
 $('login-message').textContent=configError;$('login-submit').disabled=!cloud;
 let saved=null;try{saved=await storedSession();}catch(error){$('login-message').textContent='无法恢复记住的登录，可重新登录或本地使用。'+error.message;}
 if(cloud&&saved?.url===cloud.url&&saved.session?.user?.id&&saved.session.refresh_token){
  remember=!!saved.remember;$('email').value=saved.session.user.email??'';$('remember').checked=remember;
  // Restore local account immediately; renew the session only when the user syncs.
  try{await enter(saved.session);}catch(error){$('login-message').textContent=error.message;}
 }
 // Pages are bundled with the app; a website cache must never shadow an update.
}
window.nativeEvent=async type=>{
 if(type==='pause'){if(!record)return true;await idle();if(record.extra.ActiveFocus)await features.pauseFocus();return true;}
 if(type==='refresh'&&record){await idle();record=await readRecord(key);render();return true;}
 return true;
};
window.widgetSnapshot=()=>record?record.data.Items.filter(i=>i.Date===dayKey()||(!i.Done&&i.Date&&i.Date<dayKey())).sort(taskSort).map(i=>({id:i.Id,title:i.Title,done:i.Done})):[];
window.widgetToggle=async(id,done)=>{await idle();await mutate(d=>{const item=d.Items.find(i=>i.Id===id);if(!item)throw new Error('这条待办已不存在。');item.Done=!!done;});return true;};
window.macSelfTest=async()=>{
 const deadline=Date.now()+20000;while(!window.__shixuReady){if(Date.now()>deadline)throw new Error('页面初始化超时。');await new Promise(r=>setTimeout(r,50));}
 if(location.hostname!=='127.0.0.1')throw new Error('仅允许本机自检。');
 $('local-use').click();while($('workspace').hidden){if(Date.now()>deadline)throw new Error('本地模式无法进入。');await new Promise(r=>setTimeout(r,50));}
 if(!crypto.subtle||!navigator.locks)throw new Error('WebKit 安全上下文或同步锁不可用。');
 await mutate(d=>d.Items.push({Id:uid(),Title:'虚构 Mac 自检待办',Date:dayKey(),Tags:[],Note:'',Done:false,CreatedUtc:new Date().toISOString()}));
 const before=record.data.Items.length;await window.widgetToggle(record.data.Items.at(-1).Id,true);
 if(!record.data.Items.at(-1).Done||record.data.Items.length!==before)throw new Error('本机待办保存或桌面组件完成失败。');
 for(const next of ['today','all','calendar','focus','stats','expenses','credits','appearance','widget','data']){view=next;render();if(!$('content').textContent.trim())throw new Error('页面为空：'+next);}
 await window.nativeEvent('pause');return 'Mac UI self-test passed';
};
const reminders=setInterval(async()=>{
 if(!record||busy)return;
 try{
  const now=new Date(),date=dayKey(now),time=String(now.getHours()).padStart(2,'0')+':'+String(now.getMinutes()).padStart(2,'0');
  const due=record.data.Items.filter(i=>!i.Done&&i.Reminder&&i.Date===date&&i.Time<=time&&record.reminders?.[i.Id]!==i.Date+' '+i.Time);
  if(!due.length)return;busy=true;const next=clone(record);next.reminders??={};for(const i of due)next.reminders[i.Id]=i.Date+' '+i.Time;
  record=await saveRecord(key,next,record.revision);for(const i of due)await bridge('notify',{title:i.Title,body:'待办时间已到 · '+i.Time});
 }catch(error){toast(error.message);}finally{busy=false;displayStatus();}
},15000);
window.addEventListener('pagehide',()=>{clearInterval(reminders);channel.close();});
start().then(()=>{window.__shixuReady=true;});

const revealLogin=document.getElementById("login-password-toggle");
revealLogin?.addEventListener("click",()=>{const field=document.getElementById("password");const show=field.type==="password";field.type=show?"text":"password";revealLogin.setAttribute("aria-label",show?"隐藏密码":"显示密码");revealLogin.setAttribute("aria-pressed",String(show));});
