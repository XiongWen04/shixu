using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace DeskTodo
{
    [DataContract]
    sealed class TodoSyncData
    {
        [DataMember(IsRequired = true)] public int Protocol = 1;
        [DataMember(IsRequired = true)] public List<TodoItem> Items = new List<TodoItem>();
        [DataMember(IsRequired = true)] public List<RepeatSeries> Series = new List<RepeatSeries>();

        internal static string ItemKey(TodoItem item)
        {
            return item.SeriesId == null ? item.Id : item.SeriesId + ":" + item.Date;
        }

        public static TodoSyncData From(TodoState state)
        {
            state.Validate();
            var result = new TodoSyncData { Items = state.Items.Select(CopyForSync).ToList(), Series = state.Series.Select(s => s.Copy()).ToList() };
            foreach (var rule in result.Series) rule.Template.NotifiedFor = null;
            result.Validate();
            return result;
        }

        static TodoItem CopyForSync(TodoItem source)
        {
            var item = source.Copy(); item.NotifiedFor = null;
            if (item.SeriesId != null)
                using (var hash = SHA256.Create()) item.Id = new Guid(hash.ComputeHash(Encoding.UTF8.GetBytes(ItemKey(item))).Take(16).ToArray()).ToString("N");
            return item;
        }

        public void Validate()
        {
            if (Protocol != 1) throw new InvalidDataException("不支持这个同步协议版本。");
            new TodoState { Items = Items, Series = Series }.Validate();
            if (Items.Select(ItemKey).Distinct().Count() != Items.Count)
                throw new InvalidDataException("重复待办日期冲突，请先检查本机重复任务。");
        }

        public static string Encode<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static T Decode<T>(string value)
        {
            if (value == null || Encoding.UTF8.GetByteCount(value) > 20 * 1024 * 1024)
                throw new InvalidDataException("同步数据为空或超过 20 MB。");
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(value)))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        public static TodoSyncData Merge(TodoSyncData baseline, TodoSyncData local, TodoSyncData remote, bool? preferLocal)
        {
            baseline.Validate(); local.Validate(); remote.Validate();
            var merged = new TodoSyncData {
                Items = MergeRecords(baseline.Items, local.Items, remote.Items, i => i.Id, preferLocal),
                Series = MergeRecords(baseline.Series, local.Series, remote.Series, s => s.Id, preferLocal).Select(s => s.Copy()).ToList()
            };
            foreach (var rule in merged.Series)
            {
                rule.NextIndex = local.Series.Concat(remote.Series).Concat(baseline.Series).Where(s => s.Id == rule.Id).Max(s => s.NextIndex);
            }
            merged.Validate();
            return merged;
        }

        static List<T> MergeRecords<T>(List<T> baseline, List<T> local, List<T> remote, Func<T, string> id, bool? preferLocal) where T : class
        {
            var prior = baseline.ToDictionary(id); var here = local.ToDictionary(id); var there = remote.ToDictionary(id);
            var result = new List<T>();
            foreach (string key in local.Concat(remote).Concat(baseline).Select(id).Distinct())
            {
                T old, left, right;
                prior.TryGetValue(key, out old); here.TryGetValue(key, out left); there.TryGetValue(key, out right);
                string before = Encode(old), ours = Encode(left), theirs = Encode(right);
                T winner;
                if (ours == theirs || theirs == before) winner = left;
                else if (ours == before) winner = right;
                else
                {
                    if (!preferLocal.HasValue) throw new TodoSyncConflict();
                    winner = preferLocal.Value ? left : right;
                }
                if (winner != null) result.Add(winner);
            }
            return result;
        }

        public void Apply(TodoState state)
        {
            Validate();
            var existing = state.Items.ToDictionary(ItemKey);
            var next = new List<TodoItem>();
            foreach (var record in Items)
            {
                var item = record.Copy();
                TodoItem old;
                if (existing.TryGetValue(ItemKey(item), out old))
                {
                    item.Id = old.Id;
                    if (Schedule.ReminderKey(item) == Schedule.ReminderKey(old)) item.NotifiedFor = old.NotifiedFor;
                    if (Encode(CopyForSync(old)) != Encode(record))
                        TaskCredits.Sync(state, item, DateTime.Today);
                }
                else TaskCredits.Sync(state, item, DateTime.Today);
                next.Add(item);
            }
            state.Items = next; state.Series = Series.Select(s => s.Copy()).ToList();
            state.Validate();
        }
    }

    sealed class TodoSyncConflict : InvalidOperationException
    {
        public TodoSyncConflict() : base("同一条待办或重复规则在两端都有修改。") { }
    }

    [DataContract]
    sealed class TodoSyncBaseline
    {
        [DataMember(IsRequired = true)] public string Project { get; set; }
        [DataMember(IsRequired = true)] public string UserId { get; set; }
        [DataMember(IsRequired = true)] public TodoSyncData Data { get; set; }
        [DataMember] public string LastSuccess { get; set; }
    }

    [DataContract]
    sealed class TodoSyncRow
    {
        [DataMember(Name = "user_id", IsRequired = true)] public string UserId;
        [DataMember(Name = "revision", IsRequired = true)] public string Revision;
        [DataMember(Name = "payload", IsRequired = true)] public string Payload;

        public static TodoSyncRow Request(SyncLoginConfig config, SyncLoginSession session, string method, TodoSyncRow row)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string url = "https://" + config.TokenUrl().Host + "/rest/v1/shixu_todo_sync?user_id=eq." + session.UserId;
            if (method == "PATCH") url += "&revision=eq." + row.Revision;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method; request.Accept = request.ContentType = "application/json";
            request.UserAgent = "Shixu/2.13"; request.AllowAutoRedirect = false;
            request.Headers["apikey"] = config.PublishableKey;
            request.Headers["Authorization"] = "Bearer " + session.AccessToken;
            request.Headers["Prefer"] = "return=representation";
            request.Timeout = request.ReadWriteTimeout = 15000;
            try
            {
                if (method != "GET")
                {
                    var upload = new TodoSyncRow { UserId = session.UserId, Revision = Guid.NewGuid().ToString("N"), Payload = row.Payload };
                    byte[] data = Encoding.UTF8.GetBytes(TodoSyncData.Encode(upload));
                    request.ContentLength = data.Length;
                    using (var stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var buffer = new MemoryStream())
                {
                    if (!response.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("同步服务返回无效响应。");
                    var chunk = new byte[4096]; int count;
                    while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buffer.Length + count > 24 * 1024 * 1024) throw new InvalidDataException("远端同步响应过大。");
                        buffer.Write(chunk, 0, count);
                    }
                    var rows = TodoSyncData.Decode<List<TodoSyncRow>>(Encoding.UTF8.GetString(buffer.ToArray()));
                    if (rows == null || rows.Count > 1) throw new InvalidDataException("远端账号数据无效。");
                    if (rows.Count == 0)
                    {
                        if (method == "GET") return null;
                        throw new InvalidOperationException("云端刚被其他设备修改，请再次同步。");
                    }
                    var result = rows[0]; Guid revision;
                    if (result.UserId != session.UserId || !Guid.TryParseExact(result.Revision, "N", out revision))
                        throw new InvalidDataException("远端账号或版本无效。");
                    TodoSyncData.Decode<TodoSyncData>(result.Payload).Validate();
                    return result;
                }
            }
            catch (WebException ex)
            {
                using (var response = ex.Response as HttpWebResponse)
                {
                    if (response == null) throw new InvalidOperationException("无法连接同步服务，本机改动已保存，请稍后重试。");
                    if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("登录已过期，请重新登录后同步。");
                    if ((int)response.StatusCode == 409) throw new InvalidOperationException("其他设备刚完成首次同步，请再次同步。");
                    throw new InvalidOperationException("同步服务返回 HTTP " + (int)response.StatusCode + "，请检查云端配置。");
                }
            }
        }
    }
}
