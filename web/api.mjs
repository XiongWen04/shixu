import {empty,clone,uid,parsePayload,encodePayload,merge,canonical,validate} from './core.mjs';
export class Cloud {
 constructor(config,fetcher=globalThis.fetch.bind(globalThis)){
  if(!config||!/^https:\/\/[a-z0-9]{20}\.supabase\.co\/?$/.test(config.projectUrl)||!/^sb_publishable_[A-Za-z0-9_-]{20,}$/.test(config.publishableKey))throw new Error('同步服务尚未配置。');
  this.url=config.projectUrl.replace(/\/$/,'');this.key=config.publishableKey;this.fetcher=fetcher;
 }
 async request(path,{method='GET',body,token,auth=false}={}){
  let response;
  try{response=await this.fetcher(this.url+path,{method,headers:{apikey:this.key,'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token,Prefer:'return=representation'}:{})},body:body===undefined?undefined:JSON.stringify(body),signal:AbortSignal.timeout(15000),redirect:'error',credentials:'omit',cache:'no-store'});}
  catch{throw new Error('无法连接同步服务，本机数据已保留。请检查网络后重试。');}
  if(!response.ok){
   if(auth)throw new Error(response.status===400||response.status===401?'邮箱或密码错误，或登录已过期，请重新登录。':response.status===429?'操作过于频繁，请稍后重试。':'登录服务暂时不可用，请稍后重试。');
   throw new Error(response.status===401?'登录已过期，请重新登录后同步。':response.status===409?'其他设备刚完成同步，请再次同步。':`同步服务返回 HTTP ${response.status}，本机数据已保留。`);
  }
  if(!response.headers.get('content-type')?.includes('application/json'))throw new Error('同步服务返回无效响应。');
  const text=await response.text();if(new TextEncoder().encode(text).length>24*1024*1024)throw new Error('同步响应超过大小限制。');
  try{return JSON.parse(text);}catch{throw new Error('同步服务返回无效数据。');}
 }
 async auth(grant,body){
  const value=await this.request('/auth/v1/token?grant_type='+grant,{method:'POST',body,auth:true});
  if(!value||typeof value.access_token!=='string'||typeof value.refresh_token!=='string'||!/^[a-f\d-]{36}$/i.test(value.user?.id)||typeof value.user?.email!=='string'||!Number.isFinite(value.expires_in)||value.expires_in<=0)throw new Error('登录服务返回无效会话。');
  return {...value,expires_at:Math.floor(Date.now()/1000)+value.expires_in};
 }
 login(email,password){return this.auth('password',{email,password});}
 refresh(token){return this.auth('refresh_token',{refresh_token:token});}
 async logout(session){try{await this.request('/auth/v1/logout?scope=local',{method:'POST',token:session.access_token});}catch{/* Local sign-out still clears the browser session. */}}
 async read(session){return this.row(await this.request('/rest/v1/shixu_todo_sync?user_id=eq.'+session.user.id,{token:session.access_token}),session,true);}
 row(rows,session,allowEmpty=false){
  if(!Array.isArray(rows)||rows.length>1)throw new Error('远端账号数据无效。');
  if(!rows.length){if(allowEmpty)return null;throw new Error('云端刚被其他设备修改，请再次同步。');}
  const r=rows[0];if(r.user_id!==session.user.id||!/^[a-f\d]{32}$/i.test(r.revision)||typeof r.payload!=='string')throw new Error('远端账号或版本无效。');
  parsePayload(r.payload);return r;
 }
 async write(session,data,prior){
  const path='/rest/v1/shixu_todo_sync?user_id=eq.'+session.user.id+(prior?'&revision=eq.'+prior.revision:'');
  const payload=encodePayload(data);
  const accepted=this.row(await this.request(path,{method:prior?'PATCH':'POST',token:session.access_token,body:{user_id:session.user.id,revision:uid(),payload}}),session);
  if(accepted.payload!==payload)throw new Error('云端保存结果与本次提交不一致，本机数据已保留。');
  return accepted;
 }
}
export async function syncAccount({cloud,session,record,confirmFirst,resolveConflict}){
 validate(record.data);if(record.baseline)validate(record.baseline);
 if(!record.baseline&&!(await confirmFirst()))return null;
 const row=await cloud.read(session);
 if(record.baseline&&!row)throw new Error('云端同步历史缺失，本机待办已保留，请先检查云端。');
 const remote=row?await canonical(parsePayload(row.payload)):empty();
 const local=await canonical(record.data),baseline=record.baseline?await canonical(record.baseline):empty();let merged;
 try{merged=merge(baseline,local,remote);}catch(error){
  if(!error.message.includes('冲突'))throw error;
  const choice=await resolveConflict();if(!choice)return null;merged=merge(baseline,local,remote,choice);
 }
 if(!row||encodePayload(merged)!==encodePayload(remote))await cloud.write(session,merged,row);
 return {...clone(record),data:merged,baseline:clone(merged),lastSuccess:new Date().toISOString()};
}
