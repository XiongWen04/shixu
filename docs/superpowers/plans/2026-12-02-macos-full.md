# 拾序完整 Mac 客户端实施计划

**目标：** 按已确认的完整界面构思，在 Apple Silicon Mac 提供 Windows v2.14.0 的功能范围，而非只封装线上待办网页。

**方案：** Swift/AppKit + WKWebView 原生外壳，内置离线页面，复用 web/ 待办协议。独立 macos/ 目录；不改 Windows 或线上网页。Swift 提供本地原子文件保存、备份、数据位置迁移、打开/保存对话框、菜单栏、提醒、可拖放缩放的桌面窗口及休眠/退出通知；内置 JS 提供完整业务和页面。

## 固定接口与数据

- 现有 `web/app.mjs`、`core.mjs`、`api.mjs`、HTML/CSS/品牌资产复制进构建目录；`macos/ui/` 提供扩展和覆盖，线上 web/ 不修改。
- `macos/ui/domain.mjs`：`emptyExtra()`、`validateExtra(extra)`、`applyTaskCredits(extra,previousTasks,nextTasks,today)`、`parseFullBackup(text)`、`encodeFullBackup(record)`；额外导出记账/学习/综测业务函数及可测试的计时引擎。`record.extra` 包含 Version12 相关 Expenses/Credits/FocusHistory/ActiveFocus/DailyGoalMinutes/ExpenseBalanceBase。
- `macos/ui/features.mjs`：`mountFeatures({getRecord,changeExtra,bridge,notify,escapeHtml,dayKey})` 返回 `{render(view),onTasksChanged(previous,next),pauseFocus(),getWidgetData()}`。`changeExtra(change)` 是异步事务，change 接收 extra；外部持久化完成后才刷新。页面挂载 `#content`，可更新 `#page-title`，导航值 focus/stats/expenses/credits/appearance/widget/data；无需修改父级待办编辑代码。`bridge(method,args)` 为 Promise。
- 原生桥 `macos/ui/native.mjs` 导出 `bridge(method,args={})`。window.nativeEvent(type) 处理 pause/refresh；window.widgetSnapshot() 返回任务投影；window.widgetToggle(id,done) 用同一事务保存。
- 原生方法 `loadRecord {key}` -> record/null，`saveRecord {key,record,expectedRevision}` -> revision+1；`getSettings {}` -> settings；`saveSettings {settings}` -> settings；`exportFile {name,text}`；`importFile {}` -> text/null；`chooseBackground {}` -> dataURL/null；`chooseDataDirectory {}` -> settings；`showWidget {visible}`；`setWidgetData {items}`；`notify {title,body}`；`openDataDirectory {}`。同源主窗口调用有效，其他页面拒绝。
- 默认 extra：`{Expenses:[],Credits:[],FocusHistory:[],ActiveFocus:null,DailyGoalMinutes:0,ExpenseBalanceBase:null}`。金额/分数使用十进制字符串或整数分避免浮点丢失。主任务数据继续 Protocol1；额外数据不进入云端待办 payload。全量备份与 Windows v12 兼容，导入替换不是合并。

## 工作与检查

- [x] 业务层：从 Core.cs/Focus.cs/Expenses.cs/Credits.cs 提取实际规则；先失败测试再实现。覆盖金额精度、净支出、跨年多月CSV、来源任务综测撤销、跨午夜计时、暂停/退出/休眠、日期与导入校验。
- [x] 页面：完整导航、计时C版、统计与周月报告、记账月历与录入/余额/导出、综测月历/全部/编辑、外观/背景、桌面组件控制、设置与全量数据管理；保持既定布局。
- [x] 原生外壳：只监听本机固定端口47983提供白名单页面；应用数据独立持久化；桥接请求验证、原子保存和备份；单实例、菜单栏、组件、提醒、退出/休眠暂停；测试使用单独目录。
- [x] 集成并运行全套新增检查和原网页相关检查；Mac CI 编译、原生协议/保存测试和 WKWebView 自检；生成 arm64 .app.zip 与 DMG，核验SHA256。
- [x] 审查、GitHub文档/截图/Release；Windows程序和原有数据不改动。无开发者证书时如实标明未经 Apple Developer ID 公证，不能声称已通过真实用户机器试装。

## 范围边界

保留 Windows 的所有现有功能与数据规则；Mac桌面集成使用系统对应方式。云端仍仅同步待办。真实个人数据不用于测试，不将其上传到 CI。Mac本机从网页迁入需通过同账号待办同步；不会自动读浏览器私有数据。旧工作目录不删除。
