# 拾序网页版

原生静态网页，无前端运行依赖。支持已有 Supabase 账号登录、记住登录、本地使用、待办编辑/完成/删除/撤销、日周月重复、今天/全部/月历和手动双向同步。

## 开发检查

```powershell
cd web
npm ci
npm test
```

`fake-indexeddb` 仅用于存储事务测试，不随网页部署。界面使用现有公开品牌插画，测试只使用虚构数据。

## 构建和预览

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\web\Build.ps1 -OutputPath .\dist\web-new
node .\web\preview.mjs .\dist\web-new
```

输出目录必须新建或为空。默认从本机 `拾序/sync-config.json` **只提取** `projectUrl` 与 `publishableKey`；可用 `-PublicConfigPath` 指定配置。发布目录仅包含网页文件、公开品牌图及浏览器必需的公开客户端配置，不包含原始设置、登录会话或个人数据。不得使用 `service_role`、secret key 或管理接口凭据。

## Cloudflare Pages 部署

```powershell
npx wrangler login
npx wrangler pages project create shixu-web --production-branch main
npx wrangler pages deploy .\dist\web-new --project-name shixu-web --branch main
```

也可在 Cloudflare 的 Workers & Pages 选择创建 Pages、直接上传构建目录的 ZIP。不要上传项目根目录。首次创建后记录实际项目名和网址；同名项目可能被占用。

## 数据和兼容边界

- `IndexedDB/shixu-web/accounts` 按项目及账号隔离；未登录使用独立 `local` 数据。切换模式不会自动合并。
- 本地数据、共同版本、同步时间及 revision 在同一事务中保存；每次保存保留前一副本。多个标签页用 revision 校验，手动同步另加 Web Locks。
- 沿用 Windows `TodoSyncData.Protocol=1`、任务与重复规则字段、SHA256/.NET GUID 发生项编号与 revision 条件更新。不改变 Windows 数据格式。
- 同记录冲突可选本机、云端或取消。已有历史但云端记录消失时停止。CAS 失败或本地发生并发改动均保留本地并提示重试。
- CreditPoints 使用十进制文本保留原精度，编码为 JSON 数字。学习/账单/独立综测不在协议中，完成任务关联综测由 Windows 接收后调整。
- 首次加载成功后离线缓存页面；待办仍在 IndexedDB。无痕模式和清理网站数据可能移除本机副本，请导出备份。浏览器不保证永久保存网站数据。
- 记住我会在浏览器存储 Supabase 会话，密码不保存。未勾选仅在当前标签页会话保留，退出时尝试撤销当前令牌并清空本地凭据。仅在个人设备上勾选。
- 网页提醒属性可同步，但不提供后台系统通知；到点提醒仍由 Windows 程序负责。
- 前端改版时递增 `sw.js` 缓存名。旧窗口关闭后启用新缓存，不在编辑中强行刷新。

本期不提供注册、Windows 全量备份导入或网页版学习、记账、独立综测功能。导出的 JSON 是待办同步协议备份，不能当作 Windows 的 tasks.json 导入。
