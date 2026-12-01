using System;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;
using System.Text;

namespace DeskTodo
{
    [DataContract]
    sealed class SyncLoginConfig
    {
        [DataMember(Name = "projectUrl", IsRequired = true)] public string ProjectUrl;
        [DataMember(Name = "publishableKey", IsRequired = true)] public string PublishableKey;

        public static SyncLoginConfig Read(string path)
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("同步配置文件不能超过 4 KB。");
            var config = JsonFile.Read<SyncLoginConfig>(path);
            if (config == null) throw new InvalidDataException("同步配置为空。");
            config.TokenUrl();
            return config;
        }

        public Uri TokenUrl()
        {
            if (!Regex.IsMatch(ProjectUrl ?? "", @"\Ahttps://[a-z0-9]{20}\.supabase\.co/?\z"))
                throw new InvalidDataException("请使用 Supabase 项目提供的 HTTPS 地址。");
            if (!Regex.IsMatch(PublishableKey ?? "", @"\Asb_publishable_[A-Za-z0-9_-]{20,160}\z"))
                throw new InvalidDataException("配置只能使用以 sb_publishable_ 开头的公开客户端密钥。");
            return new Uri(ProjectUrl.TrimEnd('/') + "/auth/v1/token?grant_type=password");
        }

        public SyncLoginSession SignIn(string email, string password, CancellationToken cancellation)
        {
            return Exchange("password", new LoginBody { Email = email, Password = password }, cancellation);
        }

        public SyncLoginSession Refresh(string token, CancellationToken cancellation)
        {
            return Exchange("refresh_token", new LoginBody { RefreshToken = token }, cancellation);
        }

        SyncLoginSession Exchange(string grant, LoginBody credentials, CancellationToken cancellation)
        {
            // The framework compiler can retain TLS 1.0 defaults in standalone executables.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(new Uri(TokenUrl().AbsoluteUri.Replace("grant_type=password", "grant_type=" + grant)));
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Accept = "application/json";
            request.UserAgent = "Shixu/2.12";
            request.AllowAutoRedirect = false;
            request.Headers["apikey"] = PublishableKey;
            request.Timeout = request.ReadWriteTimeout = 12000;
            using (cancellation.Register(request.Abort))
            {
                try
                {
                    using (var body = request.GetRequestStream())
                        new DataContractJsonSerializer(typeof(LoginBody)).WriteObject(body, credentials);
                    using (var response = (HttpWebResponse)request.GetResponse())
                    {
                        if (response.StatusCode != HttpStatusCode.OK || !response.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("登录服务返回了无效响应。");
                        using (var stream = response.GetResponseStream())
                        {
                            var session = SyncLoginSession.Read(stream);
                            session.ProjectHost = request.RequestUri.Host;
                            return session;
                        }
                    }
                }
                catch (WebException ex)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using (var response = ex.Response as HttpWebResponse)
                    {
                        if (response == null)
                        {
                            if (ex.Status == WebExceptionStatus.SecureChannelFailure || ex.Status == WebExceptionStatus.TrustFailure)
                                throw new InvalidOperationException("无法建立安全连接，请检查系统时间和网络证书。");
                            if (ex.Status == WebExceptionStatus.Timeout)
                                throw new InvalidOperationException("连接登录服务超时，请稍后重试。");
                            throw new InvalidOperationException("无法连接登录服务，请检查网络后重试。");
                        }
                        if (response.StatusCode == HttpStatusCode.BadRequest)
                            throw new InvalidOperationException("登录被拒绝，请检查邮箱、密码与账号状态。");
                        if (response.StatusCode == HttpStatusCode.Unauthorized)
                            throw new InvalidOperationException("公开客户端密钥无效，请检查同步配置。");
                        if ((int)response.StatusCode == 429)
                            throw new InvalidOperationException("登录请求太频繁，请稍后重试。");
                        throw new InvalidOperationException("登录服务返回 HTTP " + (int)response.StatusCode + "，请稍后重试。");
                    }
                }
            }
        }

        [DataContract]
        sealed class LoginBody
        {
            [DataMember(Name = "email", EmitDefaultValue = false)] public string Email;
            [DataMember(Name = "password", EmitDefaultValue = false)] public string Password;
            [DataMember(Name = "refresh_token", EmitDefaultValue = false)] public string RefreshToken;
        }
    }

    [DataContract]
    sealed class SyncLoginSession
    {
        [DataMember(Name = "access_token", IsRequired = true)] public string AccessToken { get; private set; }
        [DataMember(Name = "refresh_token")] public string RefreshToken { get; private set; }
        [DataMember(Name = "expires_in", IsRequired = true)] int ExpiresSeconds { get; set; }
        [DataMember(Name = "user", IsRequired = true)] LoginUser User { get; set; }
        public string ProjectHost { get; set; }
        public DateTime ExpiresUtc { get; private set; }
        public string Email { get { return User.Email; } }
        public string UserId { get { return User.Id; } }

        public static SyncLoginSession Read(Stream stream)
        {
            using (var buffer = new MemoryStream())
            {
                int count;
                var chunk = new byte[4096];
                while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (buffer.Length + count > 65536) throw new InvalidDataException("登录响应超过 64 KB。");
                    buffer.Write(chunk, 0, count);
                }
                buffer.Position = 0;
                var session = (SyncLoginSession)new DataContractJsonSerializer(typeof(SyncLoginSession)).ReadObject(buffer);
                Guid userId;
                if (session == null || String.IsNullOrWhiteSpace(session.AccessToken) || session.ExpiresSeconds < 1 ||
                    session.User == null || !Guid.TryParse(session.User.Id, out userId) || userId == Guid.Empty ||
                    String.IsNullOrWhiteSpace(session.User.Email) || session.User.Email.Length > 254)
                    throw new InvalidDataException("登录服务返回了不完整的会话。");
                session.ExpiresUtc = DateTime.UtcNow.AddSeconds(session.ExpiresSeconds);
                return session;
            }
        }

        [DataContract]
        sealed class LoginUser
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "email")] public string Email { get; set; }
        }
    }

    [DataContract]
    sealed class RememberedLogin
    {
        [DataMember] public string ProjectHost;
        [DataMember] public string UserId;
        [DataMember] public string Email;
        [DataMember] public string RefreshToken;

        [DataContract]
        sealed class Envelope
        {
            [DataMember] public string Protected;
        }

        public static void Save(string path, RememberedLogin login)
        {
            Guid id;
            if (login == null || String.IsNullOrWhiteSpace(login.RefreshToken) || login.RefreshToken.Length > 8192 ||
                !Guid.TryParse(login.UserId, out id) || String.IsNullOrWhiteSpace(login.Email) ||
                !Regex.IsMatch(login.ProjectHost ?? "", @"\A[a-z0-9]{20}\.supabase\.co\z"))
                throw new InvalidDataException("登录会话不完整，请重新登录。");
            byte[] bytes = Encoding.UTF8.GetBytes(TodoSyncData.Encode(login));
            var encrypted = new Envelope { Protected = Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)) };
            JsonFile.Write(path, encrypted);
            // Rotate both copies so an old refresh token cannot be restored from the backup.
            JsonFile.Write(path, encrypted);
        }

        public static RememberedLogin Load(string path, string project)
        {
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 65536) throw new InvalidDataException("记住登录文件无效。");
            var envelope = JsonFile.Read<Envelope>(path);
            if (envelope == null || String.IsNullOrEmpty(envelope.Protected)) return null;
            byte[] bytes = ProtectedData.Unprotect(Convert.FromBase64String(envelope.Protected), null, DataProtectionScope.CurrentUser);
            var login = TodoSyncData.Decode<RememberedLogin>(Encoding.UTF8.GetString(bytes));
            Guid id;
            if (login == null || login.ProjectHost != project || !Guid.TryParse(login.UserId, out id) ||
                String.IsNullOrWhiteSpace(login.RefreshToken) || String.IsNullOrWhiteSpace(login.Email))
                throw new InvalidDataException("记住的账号与当前项目不匹配，请重新登录。");
            return login;
        }

        public static void Clear(string path)
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
            JsonFile.Write(path, new Envelope());
            JsonFile.Write(path, new Envelope());
        }
    }
}
