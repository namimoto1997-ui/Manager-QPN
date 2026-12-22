using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using QpnManager.Application.Workspace;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf;

internal sealed class PresentationEditor : UserControl, IDisposable
{
    private readonly EditorHost _host = new();
    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
    private readonly WebView2 _web = new();
    private readonly TextBlock _status = new() { Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap };
    private readonly CancellationTokenSource _closing = new();
    private readonly LinkedDocumentItem? _source;
    private readonly MainViewModel _vm;
    private string? _session;
    private bool _saving;
    private readonly TaskCompletionSource<string?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<string?> Completion => _done.Task;
    private DirectoryInfo? _temp;
    private bool _ready;

    public PresentationEditor(MainViewModel vm, LinkedDocumentItem? source)
    {
        _vm = vm;
        _source = source;
        var panel = new DockPanel();
        var bar = new DockPanel { Background = (System.Windows.Media.Brush)FindResource("SurfaceBrush") };
        var back = new Button { Content = "←  Quay lại", Margin = new Thickness(12, 6, 0, 6),
            Style = (Style)FindResource("SecondaryButtonStyle") };
        back.Click += (_, _) => Back();
        bar.Children.Add(back);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(_web);
        Content = panel;
        Loaded += OpenAsync;
    }

    public void Back()
    {
        if (CanLeave()) _done.TrySetResult(null);
    }

    public bool CanLeave() => !_saving && (!_ready || MessageBox.Show(Window.GetWindow(this),
        "Quay lại và bỏ các thay đổi chưa lưu?", "Chuẩn hóa QPN", MessageBoxButton.YesNo,
        MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);

    public void Dispose()
    {
        _closing.Cancel();
        _web.Dispose();
        _host.Dispose();
        _http.Dispose();
        try { _temp?.Delete(true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private async void OpenAsync(object sender, RoutedEventArgs args)
    {
        Loaded -= OpenAsync;
        var ct = _closing.Token;
        _status.Text = "Đang mở trình chuẩn hóa…";
        try
        {
            _temp = Directory.CreateTempSubdirectory("QpnEdit-");
            var exe = Path.Combine(AppContext.BaseDirectory, "editor", "QPN-Report-Standardizer-Workspace.exe");
            using var resource = typeof(PresentationEditor).Assembly.GetManifestResourceStream("Workspace.Editor.exe");
            if (resource != null)
            {
                exe = Path.Combine(_temp.FullName, "Editor.exe");
                await using var output = File.Create(exe);
                await resource.CopyToAsync(output, ct);
            }
            ct.ThrowIfCancellationRequested();
            var origin = await _host.StartAsync(exe, ct, Path.Combine(_temp.FullName,"sessions"));
            _http.BaseAddress = origin;
            if (_source != null)
            {
                var file = new FileInfo(_source.FilePath);
                if (!file.Exists || file.Length is 0 or > 52428800)
                    throw new IOException("Kiểm tra đường dẫn và dung lượng PPTX (tối đa 50 MB).");
                using var form = new MultipartFormDataContent();
                form.Add(new StreamContent(file.OpenRead()), "file", "source.pptx");
                using var uploaded = await _http.PostAsync("api/sessions/upload", form, ct);
                if (!uploaded.IsSuccessStatusCode) throw new IOException("Không đọc được PPTX. Kiểm tra tệp hỏng hoặc có mật khẩu.");
                using var info = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync(ct));
                _session = Guid.Parse(info.RootElement.GetProperty("session_id").GetString()!).ToString();
            }
            await _web.EnsureCoreWebView2Async();
            ct.ThrowIfCancellationRequested();
            var page = _source == null ? origin : new Uri(origin, "?edit=" + _session + "&code=" + Uri.EscapeDataString(_source.QpnCode));
            _web.NavigationStarting += (_, e) => e.Cancel = e.Uri != page.AbsoluteUri;
            _web.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
            var theme = ThemeManager.IsDark ? "dark" : "light";
            var state = _host.ApiSession == null ? "empty" : "ready";
            await _web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync($$"""
                function applyWorkspace() {
                    document.documentElement.dataset.theme = '{{theme}}';
                    document.documentElement.dataset.workspace = '{{state}}';
                }
                document.addEventListener('DOMContentLoaded', () => {
                    const style = document.createElement('style');
                    style.textContent = `
                        html[data-workspace] {
                            --font-sans: "Segoe UI", sans-serif;
                            --color-primary:#783f82; --color-primary-hover:#60316a;
                            --color-primary-soft:#ebd9f1; --color-secondary:#995fa4;
                            --color-border-teal:#dcc2e2; --color-ring:#9857a4;
                        }
                        html[data-workspace] :is(body,#root,.desk) { background:#f8f6fa; }
                        html[data-workspace][data-theme=dark] { --color-primary-soft:#573861; --color-primary:#e1aaeb; }
                        html[data-workspace][data-theme=dark] :is(body,#root,.desk) { background:#19151e; }
                        html[data-workspace] .desk :is(.qpn-btn-primary,.qpn-btn-accent) {
                            background:#783f82; border-color:#995fa4; color:white;
                        }
                        html[data-workspace] .desk :is(.steps [aria-current],.mode,[role=tab][aria-selected=true]) {
                            background:var(--color-primary-soft)!important; color:var(--color-primary)!important;
                        }
                        html[data-workspace] .desk .file [role=button] {
                            background:var(--color-surface)!important; border-color:#a270af!important;
                            color:var(--color-foreground)!important;
                        }
                        html[data-workspace] .desk .steps [aria-current] b { background:#783f82!important; color:white!important; }
                        html[data-workspace] .desk .structure b { color:var(--color-primary); }
                        .desk :is(.steps,.choices) { flex-wrap:wrap; }
                        .desk :is(.steps button,.qpn-btn,.choices button) {
                            font-size:14px; line-height:1.4; white-space:normal; height:auto; min-height:36px;
                        }
                        .desk :is(.assembly,.supplement) { font-size:14px; }
                    `;
                    document.head.append(style);
                }, {once:true});
                if (document.documentElement) applyWorkspace();
                else document.addEventListener('readystatechange', applyWorkspace, {once:true});
                """);
            ct.ThrowIfCancellationRequested();
            if (_host.ApiSession is { } token)
            {
                _web.CoreWebView2.AddWebResourceRequestedFilter(origin.AbsoluteUri + "api/sessions/*", CoreWebView2WebResourceContext.All);
                _web.CoreWebView2.WebResourceRequested += (_, args) =>
                {
                    var uri = new Uri(args.Request.Uri);
                    if (origin.IsBaseOf(uri) && args.Request.Method == "POST" &&
                        (uri.AbsolutePath.EndsWith("/translate") || uri.AbsolutePath.EndsWith("/standardize")))
                        args.Request.Headers.SetHeader("X-Workspace-Session", token);
                };
            }
            _web.CoreWebView2.WebMessageReceived += SaveAsync;
            _ready = true;
            _web.Source = page;
            _status.Text = _source == null ? "Chuẩn hóa QPN    /    Báo cáo độc lập" : $"Hồ sơ {_source.QpnCode}   •   {_source.FileName}   •   Lưu thành bản PPTX mới theo mẫu 7 mục";
        }
        catch (Exception ex) { _status.Text = $"Không mở được tài liệu. {ex.Message}"; }
    }

    private async void SaveAsync(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_source == null || _saving || _session == null || e.Source != _web.Source.AbsoluteUri) return;
        _saving = true;
        _web.IsEnabled = false;
        try
        {
            using var body = new StringContent(e.WebMessageAsJson, Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync($"api/sessions/{_session}/export-draft", body);
            response.EnsureSuccessStatusCode();
            _done.TrySetResult(await _vm.SavePresentationAsync(_source, await response.Content.ReadAsByteArrayAsync()));
        }
        catch (Exception ex)
        {
            _web.IsEnabled = true;
            _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { error = $"Chưa lưu được. {ex.Message}" }));
        }
        finally { _saving = false; }

    }
}
