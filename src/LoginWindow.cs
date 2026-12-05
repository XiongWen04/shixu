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
            Title = "拾序"; Width = 1152; Height = 770; MinWidth = 860; MinHeight = 590;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Icon(this);
            Resources["Text"] = Brush("#142858"); Resources["Muted"] = Brush("#64728D");
            Resources["Panel"] = Brush("#FCFDFF"); Resources["Line"] = Brush("#CED7EB");
            Resources["Accent"] = Brush("#4964E8"); Resources["Background"] = Brush("#FCFDFF");
            Resources["AccentInk"] = Brushes.White; Resources["Soft"] = Brush("#E9EFFF");
            Background = Brush("#FCFDFF");
            SourceInitialized += (s, e) =>
            {
                NativeDesktop.DarkTitle(this, false);
                NativeDesktop.RegisterActivation(this, app.BasePath, () => { WindowState = WindowState.Normal; Activate(); }, () => Close());
            };
            Closed += (s, e) => { if (pending != null) pending.Cancel(); };

            var canvas = new Canvas { Width = 1534, Height = 974, Background = Brush("#FCFDFF") };
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = canvas };
            using (var stream = typeof(LoginWindow).Assembly.GetManifestResourceStream("LoginArt.png"))
                Place(canvas, new Image { Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), Stretch = Stretch.Fill }, 0, 0, 695, 974);
            BitmapSource logo;
            using (var stream = typeof(LoginWindow).Assembly.GetManifestResourceStream("LoginLogo.png"))
                logo = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Place(canvas, new Image { Source = logo }, 1040, 55, 144, 144);
            var heading = Ui.Text("欢迎回来", 48, "Text", true); heading.TextAlignment = TextAlignment.Center;
            Place(canvas, heading, 852, 213, 520, 66);
            var intro = Ui.Text("登录拾序，让待办在设备间同步", 24, "Muted"); intro.TextAlignment = TextAlignment.Center;
            Place(canvas, intro, 812, 280, 600, 40);
            Place(canvas, Ui.Text("邮箱", 22, "Text", true), 852, 337, 520, 34);
            var email = new TextBox { MaxLength = 254, FontSize = 23, Padding = new Thickness(18, 10, 18, 10) };
            AutomationProperties.SetName(email, "登录邮箱"); Place(canvas, email, 852, 376, 520, 54);
            var emailHint = Ui.Text("输入邮箱地址", 23, "Muted"); emailHint.Opacity = 0.65; emailHint.IsHitTestVisible = false;
            Place(canvas, emailHint, 870, 386, 470, 34);
            email.TextChanged += (s, e) => { emailHint.Visibility = email.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            Place(canvas, Ui.Text("密码", 22, "Text", true), 852, 451, 520, 34);
            var password = new PasswordBox { MaxLength = 1024, FontSize = 23, Padding = new Thickness(18, 10, 54, 10) };
            password.SetResourceReference(Control.ForegroundProperty, "Text");
            password.SetResourceReference(Control.BackgroundProperty, "Panel");
            password.SetResourceReference(Control.BorderBrushProperty, "Line");
            password.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='PasswordBox'>" +
                "<Border CornerRadius='12' BorderThickness='1.5' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>" +
                "<ScrollViewer x:Name='PART_ContentHost' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/></Border></ControlTemplate>");
            AutomationProperties.SetName(password, "登录密码"); Place(canvas, password, 852, 490, 520, 54);
            var eyeShape = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2,12 C7,3 17,3 22,12 C17,21 7,21 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12"), Stroke = Brush("#75829D"), StrokeThickness = 2, Width = 24, Height = 20, Stretch = Stretch.Uniform };
            var eye = new Button { Content = eyeShape, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "显示密码" };
            AutomationProperties.SetName(eye, "显示密码"); Place(canvas, eye, 1320, 493, 46, 48);
            TextBox visiblePassword = null;
            eye.Click += (s, e) =>
            {
                if (!password.IsEnabled) return;
                if (visiblePassword == null)
                {
                    visiblePassword = new TextBox { Text = password.Password, MaxLength = 1024, FontSize = 23, Padding = new Thickness(18, 10, 54, 10) };
                    visiblePassword.TextChanged += (sender, args) => { password.Password = visiblePassword.Text; };
                    Place(canvas, visiblePassword, 852, 490, 520, 54); Canvas.SetZIndex(eye, 1); visiblePassword.Focus();
                    eye.ToolTip = "隐藏密码"; AutomationProperties.SetName(eye, "隐藏密码");
                }
                else { canvas.Children.Remove(visiblePassword); visiblePassword = null; password.Focus(); eye.ToolTip = "显示密码"; AutomationProperties.SetName(eye, "显示密码"); }
            };
            var remember = new CheckBox { Content = "记住我", FontSize = 22, ToolTip = "在当前 Windows 用户下加密保存登录会话" };
            remember.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'><StackPanel Orientation='Horizontal' VerticalAlignment='Center'><Border x:Name='Box' Width='26' Height='26' CornerRadius='4' BorderThickness='1.5' BorderBrush='#B6C4E4' Background='White'><Path x:Name='Tick' Data='M 4,12 L 10,18 L 21,6' Stroke='White' StrokeThickness='2.5' Visibility='Collapsed'/></Border><ContentPresenter Margin='12,0,0,0' VerticalAlignment='Center'/></StackPanel><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='Box' Property='Background' Value='#4964E8'/><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='#4964E8'/><Setter TargetName='Box' Property='BorderThickness' Value='3'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
            AutomationProperties.SetName(remember, "记住我"); Place(canvas, remember, 852, 565, 520, 38);
            var status = Ui.Text("", 17, "Muted"); AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite); Place(canvas, status, 852, 605, 520, 38);
            var login = new Button { Content = "登录", IsDefault = true, FontSize = 24 };
            login.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            AutomationProperties.SetName(login, "登录"); Place(canvas, login, 852, 623, 520, 57);
            // Status only takes space when a message exists; it stays above the action.
            Canvas.SetTop(status, 598); status.FontSize = 14; status.Height = 24;
            Place(canvas, new Border { Background = Brush("#CAD4E9") }, 852, 720, 218, 1);
            Place(canvas, new Border { Background = Brush("#CAD4E9") }, 1154, 720, 218, 1);
            var divider = Ui.Text("或", 22, "Muted"); divider.TextAlignment = TextAlignment.Center; Place(canvas, divider, 1082, 704, 60, 34);
            var offline = Ui.Button("本地使用", () => { app.SyncSession = null; DialogResult = true; }); offline.FontSize = 24;
            Place(canvas, offline, 852, 761, 520, 54);
            var hint = Ui.Text("离线使用，数据保存在这台设备", 22, "Muted"); hint.TextAlignment = TextAlignment.Center; Place(canvas, hint, 812, 849, 600, 40);
            var scope = Ui.Text("云端目前仅同步待办", 18, "Muted"); scope.TextAlignment = TextAlignment.Center; Place(canvas, scope, 852, 889, 520, 32);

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
                if (visiblePassword != null) { canvas.Children.Remove(visiblePassword); visiblePassword = null; }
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

        static void Place(Canvas canvas, FrameworkElement element, double x, double y, double width, double height)
        {
            element.Width = width; element.Height = height; Canvas.SetLeft(element, x); Canvas.SetTop(element, y); canvas.Children.Add(element);
        }

        static Brush Brush(string color) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); }
    }
}
