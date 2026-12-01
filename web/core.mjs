export const empty = () => ({Protocol:1,Items:[],Series:[]});
export const clone = value => structuredClone(value);
export const uid = () => crypto.randomUUID().replaceAll('-','');
const guid = value => typeof value==='string' && /^(?:[a-f\d]{32}|[a-f\d]{8}-[a-f\d]{4}-[a-f\d]{4}-[a-f\d]{4}-[a-f\d]{12})$/i.test(value);
const fail = text => {throw new Error(text);};
export function validDate(value){
 if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value)||value<'0001-01-01')return false;
 const d=new Date(value+'T12:00:00Z');return !isNaN(d)&&d.toISOString().slice(0,10)===value;
}
export function dayKey(d=new Date()){return `${String(d.getFullYear()).padStart(4,'0')}-${String(d.getMonth()+1).padStart(2,'0')}-${String(d.getDate()).padStart(2,'0')}`;}
export function addDays(key,days){const d=new Date(key+'T12:00:00Z');d.setUTCDate(d.getUTCDate()+days);return d.getUTCFullYear()>9999||d.getUTCFullYear()<1?null:d.toISOString().slice(0,10);}
const decimal=value=>String(value).replace(/\.0+$/,'').replace(/(\.\d*?)0+$/,'$1');
function normalizeItem(value){
 const item={CreatedUtc:null,Date:null,Done:false,Note:null,Tags:[],...value};
 for(const key of ['Time','Location','SeriesId','NotifiedFor'])if(item[key]==null)delete item[key];
 delete item.NotifiedFor;
 for(const key of ['Important','Reminder'])if(!item[key])delete item[key];
 if(Number(item.CreditPoints||0)===0)delete item.CreditPoints;else item.CreditPoints=decimal(item.CreditPoints);
 return item;
}
export function normalize(data){return {Protocol:data.Protocol,Items:data.Items.map(normalizeItem),Series:data.Series.map(s=>({...s,Template:normalizeItem(s.Template)}))};}
export function parsePayload(text){
 if(typeof text!=='string'||new TextEncoder().encode(text).length>20*1024*1024)fail('同步数据为空或超过 20 MB。');
 // Preserve .NET decimal text before JavaScript can round it to a double.
 let next='',position=0; const strings=/"(?:\\.|[^"\\])*"/g;let match;
 while((match=strings.exec(text))){
  next+=text.slice(position,strings.lastIndex);position=strings.lastIndex;
  if(match[0]==='"CreditPoints"'){
   const number=/^(\s*:\s*)(-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)/.exec(text.slice(position));
   if(number){next+=number[1]+JSON.stringify(number[2]);position+=number[0].length;strings.lastIndex=position;}
  }
 }
 const data=JSON.parse(next+text.slice(position));validate(data);return normalize(data);
}
export function encodePayload(data){
 validate(data);
 function encode(v,key){
  if(key==='CreditPoints'){const raw=String(v);if(!/^\d+(?:\.\d+)?$/.test(raw))fail('综测分数无效。');return raw;}
  if(Array.isArray(v))return '['+v.map(x=>encode(x)).join(',')+']';
  if(v&&typeof v==='object')return '{'+Object.keys(v).sort().filter(k=>v[k]!==undefined).map(k=>JSON.stringify(k)+':'+encode(v[k],k)).join(',')+'}';
  return JSON.stringify(v);
 }
 return encode(normalize(data));
}
export function validate(data){
 if(!data||data.Protocol!==1||!Array.isArray(data.Items)||!Array.isArray(data.Series)||data.Items.length>10000||data.Series.length>1000)fail('待办同步格式无效或数量超限。');
 const rules=new Set();
 function checkItem(i,template=false){
  if(!i||!guid(i.Id)||typeof i.Title!=='string'||!i.Title.trim()||i.Title.length>200)fail('待办编号或标题无效，标题最多 200 字。');
  for(const [key,max]of [['Note',4000],['Location',200],['CreatedUtc',200]])if(i[key]!=null&&(typeof i[key]!=='string'||i[key].length>max))fail('待办文字内容无效或过长。');
  if(!Array.isArray(i.Tags)||i.Tags.length>10||i.Tags.some(t=>typeof t!=='string'||!t.trim()||t!==t.trim()||t.length>20||/[,，;；]/.test(t))||new Set(i.Tags.map(t=>t.toLowerCase())).size!==i.Tags.length)fail('标签最多 10 个，每个最多 20 字且不能重复。');
  if(i.Date!=null&&!validDate(i.Date))fail('待办日期无效。');
  if(i.Time!=null&&(!i.Date||typeof i.Time!=='string'||!/^([01]\d|2[0-3]):[0-5]\d$/.test(i.Time)))fail('时间需要日期，范围为 00:00 至 23:59。');
  if(i.Reminder&&!i.Time)fail('提醒需要日期和时间。');
  for(const k of ['Done','Important','Reminder'])if(i[k]!=null&&typeof i[k]!=='boolean')fail('待办状态无效。');
  if(i.CreditPoints!=null&&(!/^\d+(?:\.\d{1,28})?$/.test(String(i.CreditPoints))||Number(i.CreditPoints)>10000))fail('综测分数无效，范围为 0 至 10000。');
  if(i.SeriesId!=null&&(template||!rules.has(i.SeriesId)))fail('待办的重复规则不存在。');
 }
 for(const r of data.Series){
  if(!r||!guid(r.Id)||rules.has(r.Id)||!['daily','weekly','monthly'].includes(r.Kind)||!Number.isInteger(r.NextIndex)||r.NextIndex<1||r.NextIndex>3652059||!r.Template?.Date)fail('重复规则无效。');
  rules.add(r.Id);checkItem(r.Template,true);
 }
 const ids=new Set(),occurrences=new Set();
 for(const i of data.Items){checkItem(i);if(ids.has(i.Id))fail('待办编号重复。');ids.add(i.Id);const key=i.SeriesId?i.SeriesId+':'+i.Date:i.Id;if(occurrences.has(key))fail('重复待办日期冲突。');occurrences.add(key);}
 return data;
}
export function merge(baseline,local,remote,preference){
 for(const d of [baseline,local,remote])validate(d);
 const [base,here,there]=[baseline,local,remote].map(normalize);
 // Deep stable encoding includes template fields and tags; property order is irrelevant.
 const stable=v=>v==null?'null':Array.isArray(v)?'['+v.map(stable).join(',')+']':typeof v==='object'?'{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+stable(v[k])).join(',')+'}':JSON.stringify(v);
 function records(key){
  const [b,l,r]=[base,here,there].map(d=>new Map(d[key].map(v=>[v.Id,v]))),result=[];
  for(const id of new Set([...l.keys(),...r.keys(),...b.keys()])){
   const old=b.get(id),left=l.get(id),right=r.get(id);let winner;
   if(stable(left)===stable(right)||stable(right)===stable(old))winner=left;
   else if(stable(left)===stable(old))winner=right;
   else if(preference==='local')winner=left;
   else if(preference==='remote')winner=right;
   else fail('同一条待办或重复规则在两端修改，存在同步冲突。');
   if(winner)result.push(clone(winner));
  }
  return result;
 }
 const merged={Protocol:1,Items:records('Items'),Series:records('Series')};
 for(const r of merged.Series)r.NextIndex=Math.max(...[...base.Series,...here.Series,...there.Series].filter(x=>x.Id===r.Id).map(x=>x.NextIndex));
 validate(merged);return merged;
}
export async function occurrenceId(seriesId,date){
 const bytes=new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(seriesId+':'+date)));
 return [3,2,1,0,5,4,7,6,8,9,10,11,12,13,14,15].map(i=>bytes[i].toString(16).padStart(2,'0')).join('');
}
export async function canonical(data){const d=normalize(clone(data));for(const i of d.Items)if(i.SeriesId)i.Id=await occurrenceId(i.SeriesId,i.Date);validate(d);return d;}
export function dateAt(rule,index){
 if(rule.Kind!=='monthly')return addDays(rule.Template.Date,index*(rule.Kind==='weekly'?7:1));
 const [year,month,day]=rule.Template.Date.split('-').map(Number);const total=year*12+month-1+index,y=Math.floor(total/12),m=total%12+1;
 if(y>9999||y<1)return null;
 const last=new Date(`${String(y).padStart(4,'0')}-${String(m).padStart(2,'0')}-01T12:00:00Z`);last.setUTCMonth(last.getUTCMonth()+1);last.setUTCDate(0);
 return `${String(y).padStart(4,'0')}-${String(m).padStart(2,'0')}-${String(Math.min(day,last.getUTCDate())).padStart(2,'0')}`;
}
export async function expand(data,through){
 for(const rule of data.Series){let date;while((date=dateAt(rule,rule.NextIndex))&&date<=through){
  if(data.Items.length>=10000)fail('待办已达 10000 条，请先导出备份并清理历史。');
  if(!data.Items.some(i=>i.SeriesId===rule.Id&&i.Date===date))data.Items.push({...clone(rule.Template),Id:await occurrenceId(rule.Id,date),Date:date,SeriesId:rule.Id,Done:false});
  rule.NextIndex++;
 }}validate(data);return data;
}
export function stopRepeating(data,item){
 const seriesId=item.SeriesId;
 data.Series=data.Series.filter(r=>r.Id!==seriesId);
 data.Items=data.Items.filter(i=>i.SeriesId!==seriesId||i.Done||i.Date<=item.Date);
 for(const i of data.Items)if(i.SeriesId===seriesId)delete i.SeriesId;
}
