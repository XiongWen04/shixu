const pending=new Map();let counter=0;
window.__shixuReply=(id,result,error)=>{
 const request=pending.get(id);if(!request)return;pending.delete(id);clearTimeout(request.timer);
 if(error)request.reject(new Error(error));else request.resolve(result);
};
export function bridge(method,args={}){
 return new Promise((resolve,reject)=>{
  if(!window.webkit?.messageHandlers?.native){reject(new Error('本机服务尚未就绪，请重新打开拾序。'));return;}
  const id=++counter;
  const timer=setTimeout(()=>{pending.delete(id);reject(new Error('本机操作超时，原数据仍然保留。'));},['importFile','exportFile','chooseBackground','chooseDataDirectory'].includes(method)?600000:30000);
  pending.set(id,{resolve,reject,timer});
  try{window.webkit.messageHandlers.native.postMessage({id,method,args});}catch(e){pending.delete(id);clearTimeout(timer);reject(e);}
 });
}
