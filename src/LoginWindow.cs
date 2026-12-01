using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskTodo
{
    sealed class LoginWindow : Window
    {
        CancellationTokenSource pending;

        public LoginWindow(AppController app)
        {
            Title = "拾序"; Width = 960; Height = 660; MinWidth = 800; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Icon(this);
            Resources["Text"] = Brush("#203B29"); Resources["Muted"] = Brush("#687563");
            Resources["Panel"] = Brush("#FCF9F2"); Resources["Line"] = Brush("#B9BCAE");
            Resources["Accent"] = Brush("#365C32"); Resources["Background"] = Brush("#FCF9F2");
            Background = Brush("#FCF9F2");
            SourceInitialized += (s, e) =>
            {
                NativeDesktop.DarkTitle(this, false);
                NativeDesktop.RegisterActivation(this, app.BasePath, () => { WindowState = WindowState.Normal; Activate(); }, () => Close());
            };
            Closed += (s, e) => { if (pending != null) pending.Cancel(); };

            var root = new Grid(); Content = root;
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55, GridUnitType.Star) });
            var art = new Grid { ClipToBounds = true };
            using (var stream = typeof(LoginWindow).Assembly.GetManifestResourceStream("LoginArt.png"))
                art.Children.Add(new Image { Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), Stretch = Stretch.UniformToFill });
            var brand = new StackPanel { Margin = new Thickness(40, 54, 15, 0), VerticalAlignment = VerticalAlignment.Top };
            brand.Children.Add(Ui.Text("拾序", 46, "Text", true));
            var slogan = Ui.Text("拾起日常的秩序", 17, "Text"); slogan.Margin = new Thickness(0, 10, 0, 0);
            brand.Children.Add(slogan); art.Children.Add(brand); root.Children.Add(art);

            var form = new StackPanel { Margin = new Thickness(44, 30, 44, 30), VerticalAlignment = VerticalAlignment.Center };
            var scroll = Ui.Scroll(form); Grid.SetColumn(scroll, 1); root.Children.Add(scroll);
            var heading = Ui.Text("欢迎回来", 34, "Text", true); heading.Margin = new Thickness(0, 0, 0, 30);
            form.Children.Add(heading);
            form.Children.Add(Ui.Text("邮箱", 14, "Text", true));
            var email = new TextBox { MaxLength = 254, Margin = new Thickness(0, 8, 0, 18) };
            AutomationProperties.SetName(email, "登录邮箱"); form.Children.Add(email);
            form.Children.Add(Ui.Text("密码", 14, "Text", true));
            var password = new PasswordBox { MaxLength = 1024, Padding = new Thickness(11, 9, 11, 9), Margin = new Thickness(0, 8, 0, 0) };
            password.SetResourceReference(Control.ForegroundProperty, "Text");
            password.SetResourceReference(Control.BackgroundProperty, "Panel");
            password.SetResourceReference(Control.BorderBrushProperty, "Line");
            password.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='PasswordBox'>" +
                "<Border CornerRadius='9' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}'>" +
                "<ScrollViewer x:Name='PART_ContentHost' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/></Border></ControlTemplate>");
            AutomationProperties.SetName(password, "登录密码"); form.Children.Add(password);
            var remember = new CheckBox { Content = "记住我", Margin = new Thickness(0, 14, 0, 0), ToolTip = "在当前 Windows 用户下加密保存登录会话" };
            AutomationProperties.SetName(remember, "记住我"); form.Children.Add(remember);
            var status = Ui.Text("", 12, "Muted"); status.MinHeight = 42; status.Margin = new Thickness(0, 10, 0, 8);
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite); form.Children.Add(status);
            var login = new Button { Content = "登录", IsDefault = true, MinHeight = 44 };
            login.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            AutomationProperties.SetName(login, "登录"); form.Children.Add(login);
            var offline = Ui.Button("本地使用", () => { app.SyncSession = null; DialogResult = true; });
            offline.MinHeight = 44; offline.Margin = new Thickness(0, 14, 0, 0); form.Children.Add(offline);
            var hint = Ui.Text("离线使用，数据保存在这台设备", 12, "Muted");
            hint.TextAlignment = TextAlignment.Center; hint.Margin = new Thickness(0, 12, 0, 0); form.Children.Add(hint);

            SyncLoginConfig config = null;
            if (File.Exists(app.SyncConfigPath))
            {
                try { config = SyncLoginConfig.Read(app.SyncConfigPath); }
                catch { status.Text = "登录配置无效，可先本地使用并在设置中更新。"; }
            }
            else status.Text = "可先本地使用，在设置中配置登录账号。";
            login.IsEnabled = config != null;
            RememberedLogin saved = null;
            if (config != null)
            {
                try { saved = RememberedLogin.Load(app.RememberedLoginPath, config.TokenUrl().Host); }
                catch { status.Text = "已保存的登录信息不可用，请重新登录。"; }
                if (saved != null) { email.Text = saved.Email; remember.IsChecked = true; }
            }
            Func<bool, Task> authenticate = async restore =>
            {
                if (pending != null || config == null) return;
                string address = email.Text.Trim(), secret = password.Password;
                if (!restore && (!address.Contains("@") || String.IsNullOrEmpty(secret)))
                {
                    status.Text = "请输入邮箱和密码。"; return;
                }
                pending = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var attempt = pending;
                email.IsEnabled = password.IsEnabled = login.IsEnabled = remember.IsEnabled = false;
                password.Clear(); status.Text = restore ? "正在恢复登录…" : "正在登录…";
                try
                {
                    var session = await Task.Run(() => restore ? config.Refresh(saved.RefreshToken, attempt.Token) : config.SignIn(address, secret, attempt.Token));
                    attempt.Token.ThrowIfCancellationRequested();
                    if (restore && session.UserId != saved.UserId) throw new InvalidOperationException("恢复的账号不一致，请重新登录。");
                    app.AcceptSyncLogin(session, remember.IsChecked == true);
                    DialogResult = true;
                }
                catch (OperationCanceledException) { status.Text = "登录超时，可重试或选择本地使用。"; }
                catch (InvalidOperationException ex) { status.Text = ex.Message; }
                catch { status.Text = "登录失败，请稍后重试。"; }
                finally
                {
                    pending = null; attempt.Dispose();
                    email.IsEnabled = password.IsEnabled = login.IsEnabled = remember.IsEnabled = true;
                }
            };
            login.Click += async (s, e) => await authenticate(false);
            Loaded += async (s, e) => { if (saved != null && !app.TestMode) await authenticate(true); };
        }

        static Brush Brush(string color) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); }
    }
}
