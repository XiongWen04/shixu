import {readFile,writeFile,copyFile,mkdir,readdir} from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const root=fileURLToPath(new URL('../',import.meta.url));
export async function prepare({output,config}){
 if(!/^https:\/\/[a-z0-9]{20}\.supabase\.co\/?$/.test(config?.projectUrl)||!/^sb_publishable_[A-Za-z0-9_-]{20,}$/.test(config?.publishableKey))throw new Error('A standard project URL and publishable client key are required.');
 try{if((await readdir(output)).length)throw new Error('Output must be empty.');}catch(e){if(e.code!=='ENOENT')throw e;}
 await mkdir(path.join(output,'assets','skins'),{recursive:true});
 for(const file of ['core.mjs','api.mjs','style.css'])await copyFile(path.join(root,'web',file),path.join(output,file));
 for(const file of ['app.mjs','storage.mjs','native.mjs','domain.mjs','features.mjs','features.css'])await copyFile(path.join(root,'macos/ui',file),path.join(output,file));
 for(const [from,to] of [['AppLogo.png','logo.png'],['LoginArt.png','login.png'],['LoginLogo.png','login-logo.png'],['Skins/mountain.png','skins/mountain.png'],['Skins/sunlit.png','skins/sunlit.png']])await copyFile(path.join(root,'src',from),path.join(output,'assets',to));
 let html=await readFile(path.join(root,'web/index.html'),'utf8');
 const nav=[['focus','学习','◷'],['stats','学习统计','▥'],['expenses','记账','▤'],['credits','综测加分','☆'],['appearance','外观','◈'],['widget','桌面组件','▦'],['data','数据与备份','▣']];
 html=html.replace('</nav>',nav.map(([view,label,icon])=>`<button data-view="${view}"><span aria-hidden="true">${icon}</span>${label}</button>`).join('')+'</nav>');
 html=html.replace('</head>','<meta name="shixu-desktop" content="mac"><link rel="stylesheet" href="features.css"></head>');
 html=html.replace('这是Windows','这是Mac').replaceAll('此浏览器','这台 Mac').replaceAll('当前浏览器','这台 Mac').replaceAll('浏览器本机','Mac 本机').replaceAll('网页版','Mac 版');
 html=html.replace('<small>WEB</small>','<small>MAC</small>').replace('aria-label="设置与备份"','aria-label="账号与同步"').replace('<span class="nav-label">设置与备份</span>','<span class="nav-label">账号与同步</span>');
 html=html.replace('网页保留提醒设置；到点通知请使用正在运行的 Windows 客户端。','到点提醒需要拾序保持运行。').replace('学习、记账和独立综测记录继续保存在 Windows 上。','学习、记账和独立综测数据保存在这台 Mac，暂不参与云端同步。');
 html=html.replace('完成状态同步到 Windows 后，按原有规则调整关联分数。','完成后计入本机综测；撤销完成会撤回关联分数。');
 html=html.replace('清理网站数据或使用无痕窗口可能丢失本机副本，请定期导出备份。','数据保存在应用的本机目录，请定期导出完整备份。');
 await writeFile(path.join(output,'index.html'),html);
 await writeFile(path.join(output,'config.json'),JSON.stringify({projectUrl:config.projectUrl.replace(/\/$/,''),publishableKey:config.publishableKey}));
 return output;
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
 const args=process.argv.slice(2),value=name=>args[args.indexOf(name)+1];
 if(!args.includes('--config')||!args.includes('--output'))throw new Error('Usage: node macos/prepare.mjs --config <public-config> --output <new-empty-directory>');
 await prepare({output:path.resolve(value('--output')),config:JSON.parse(await readFile(value('--config'),'utf8'))});
 console.log('Offline Mac UI prepared.');
}
