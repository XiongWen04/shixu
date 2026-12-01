using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DeskTodo
{
    public partial class AppController
    {
        internal bool SyncBusy { get; private set; }
        internal string SyncStatus { get; private set; }
        internal event Action SyncChanged;

        internal async void SyncTodos(Window owner)
        {
            if (SyncBusy) return;
            var session = SyncSession;
            if (session == null)
            {
                MessageBox.Show(owner, "请在设置的数据同步区登录后，再同步待办。", "同步待办");
                return;
            }
            SyncBusy = true;
            UpdateSyncStatus("正在同步…");
            try
            {
                var config = SyncLoginConfig.Read(SyncConfigPath);
                string project = config.TokenUrl().Host;
                if (project != session.ProjectHost) throw new InvalidOperationException("项目配置已变化，请重新登录。");
                if (session.ExpiresUtc <= DateTime.UtcNow.AddSeconds(30))
                {
                    var saved = RememberedLogin.Load(RememberedLoginPath, project);
                    if (saved == null || saved.UserId != session.UserId) throw new InvalidOperationException("登录已过期，请重新登录后同步。");
                    var prior = session;
                    using (var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15)))
                        session = await Task.Run(() => config.Refresh(saved.RefreshToken, timeout.Token));
                    if (Exiting || SyncSession != prior || session.UserId != saved.UserId ||
                        SyncLoginConfig.Read(SyncConfigPath).ProjectUrl != config.ProjectUrl)
                        throw new InvalidOperationException("登录或配置已变化，请重新同步。");
                    AcceptSyncLogin(session, true);
                }
                var store = Store;
                string baselinePath = Path.Combine(store.DirectoryPath, "sync-state-" + Program.Hash(project + session.UserId) + ".json");
                bool hasBaseline = File.Exists(baselinePath);
                TodoSyncBaseline baseline;
                if (hasBaseline)
                {
                    baseline = JsonFile.Read<TodoSyncBaseline>(baselinePath);
                    if (baseline == null || baseline.Project != project || baseline.UserId != session.UserId || baseline.Data == null)
                        throw new InvalidDataException("同步历史无效，请保留本机数据和同步文件以便恢复。");
                    baseline.Data.Validate();
                }
                else
                {
                    if (File.Exists(baselinePath + ".bak")) throw new InvalidDataException("同步历史缺失但存在备份，请先恢复同步历史。");
                    if (MessageBox.Show(owner, "首次同步将把本机待办上传到账号 " + session.Email +
                        "，并把云端待办保存到本机。包括重复规则、完成状态及后续删除。\n\n确认开始？",
                        "首次同步待办", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    baseline = new TodoSyncBaseline { Project = project, UserId = session.UserId, Data = new TodoSyncData() };
                }

                var remoteRow = await Task.Run(() => TodoSyncRow.Request(config, session, "GET", null));
                EnsureSyncContext(session, store, config);
                if (hasBaseline && remoteRow == null)
                    throw new InvalidDataException("云端同步历史缺失。本机待办已保留，请检查云端数据后再同步。");
                var remote = remoteRow == null ? new TodoSyncData() : TodoSyncData.Decode<TodoSyncData>(remoteRow.Payload);
                var local = TodoSyncData.From(store.State);
                TodoSyncData merged;
                try { merged = TodoSyncData.Merge(baseline.Data, local, remote, null); }
                catch (TodoSyncConflict)
                {
                    var choice = MessageBox.Show(owner,
                        "同一条待办或重复规则在本机和云端都有修改。\n\n选“是”采用本机冲突记录，选“否”采用云端冲突记录，选“取消”保留两端现状。\n其他没有冲突的记录仍会合并。",
                        "处理同步冲突", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Cancel) return;
                    // A modal dialog can process edits in other windows.
                    local = TodoSyncData.From(store.State);
                    merged = TodoSyncData.Merge(baseline.Data, local, remote, choice == MessageBoxResult.Yes);
                }
                var validation = store.State.Copy();
                merged.Apply(validation);
                string payload = TodoSyncData.Encode(merged);
                if (remoteRow == null || payload != remoteRow.Payload)
                {
                    var upload = new TodoSyncRow { Revision = remoteRow == null ? null : remoteRow.Revision, Payload = payload };
                    string method = remoteRow == null ? "POST" : "PATCH";
                    var accepted = await Task.Run(() => TodoSyncRow.Request(config, session, method, upload));
                    if (accepted.Payload != payload) throw new InvalidDataException("云端保存结果与本次提交不一致。");
                }
                EnsureSyncContext(session, store, config);
                if (TodoSyncData.Encode(TodoSyncData.From(store.State)) != TodoSyncData.Encode(local))
                    throw new InvalidOperationException("同步期间本机待办又有修改。云端已保留本次提交，本机保留最新修改，请再次同步。");
                if (TodoSyncData.Encode(local) != payload) store.ChangeState(merged.Apply);
                baseline.Data = merged; baseline.LastSuccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                try { JsonFile.Write(baselinePath, baseline); }
                catch { throw new IOException("待办已保存到两端，但同步历史保存失败。请保留同步文件并检查目录权限。"); }
                deleted = null;
                Refresh();
                UpdateSyncStatus("同步成功 · " + baseline.LastSuccess);
                MessageBox.Show(owner, "待办已同步到云端和本机。\n共 " + merged.Items.Count + " 条待办。", "同步完成");
            }
            catch (Exception ex)
            {
                UpdateSyncStatus("同步未完成 · " + ex.Message);
                if (!Exiting) MessageBox.Show(owner, ex.Message, "同步未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                SyncBusy = false;
                if (SyncStatus == "正在同步…") UpdateSyncStatus("同步已取消");
                else if (SyncChanged != null) SyncChanged();
            }
        }

        void EnsureSyncContext(SyncLoginSession session, DataStore store, SyncLoginConfig config)
        {
            if (Exiting || SyncSession != session || Store != store ||
                SyncLoginConfig.Read(SyncConfigPath).ProjectUrl != config.ProjectUrl)
                throw new InvalidOperationException("登录、配置或数据位置已变化，本次同步已停止。");
        }

        void UpdateSyncStatus(string message)
        {
            SyncStatus = message;
            if (SyncChanged != null) SyncChanged();
        }
    }

    static class SyncPanel
    {
        internal static Button Button(AppController app, Window owner)
        {
            var button = Ui.Button("同步待办", () => app.SyncTodos(owner), "Quiet");
            Action refresh = () =>
            {
                button.IsEnabled = !app.SyncBusy;
                button.Content = app.SyncBusy ? "正在同步…" : "同步待办";
                button.ToolTip = app.SyncStatus ?? "手动上传并拉取当前账号的待办";
            };
            AutomationProperties.SetName(button, "同步待办");
            button.Loaded += (s, e) => { app.SyncChanged += refresh; refresh(); };
            button.Unloaded += (s, e) => app.SyncChanged -= refresh;
            return button;
        }
    }
}
