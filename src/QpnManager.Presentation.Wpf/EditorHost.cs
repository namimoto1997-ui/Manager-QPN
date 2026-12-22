using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace QpnManager.Presentation.Wpf;

/// <summary>Starts only the configured local editor process and waits for its health endpoint.</summary>
internal sealed class EditorHost : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(1) };
    private Process? _process;
    public string? ApiSession { get; private set; }

    public async Task<Uri> StartAsync(string editorPath, CancellationToken ct = default, string? sessions = null)
    {
        if (_process is { HasExited: false })
        {
            throw new InvalidOperationException("Trình sửa QPN đang chạy.");
        }

        if (!File.Exists(editorPath))
        {
            throw new FileNotFoundException("Không tìm thấy chương trình sửa QPN.", editorPath);
        }

        var port = ReserveAvailablePort();
        var uri = new Uri($"http://127.0.0.1:{port}/");
        var isPythonScript = string.Equals(Path.GetExtension(editorPath), ".py", StringComparison.OrdinalIgnoreCase);
        var executable = isPythonScript
            ? Path.Combine(Path.GetDirectoryName(editorPath)!, ".venv", "Scripts", "python.exe")
            : editorPath;
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("Không tìm thấy Python của tool sửa QPN.", executable);
        }

        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(editorPath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        if (isPythonScript)
        {
            start.ArgumentList.Add(editorPath);
        }

        start.Environment["QPN_PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["QPN_NO_BROWSER"] = "1";
        if (sessions != null)
        {
            start.Environment["QPN_SESSIONS_DIR"] = sessions;
            start.Environment["QPN_RULES_PATH"] = Path.Combine(AppContext.BaseDirectory, "data", "editor-rules.json");
            start.Environment["QPN_DISABLE_COM_RENDER"] = "1";
            if (WorkspaceApi.Load() is { } config)
            {
                ApiSession = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                start.Environment["QPN_AI_SESSION"] = ApiSession;
                start.Environment["QPN_AI_KEY"] = config.Key;
                start.Environment["QPN_AI_URL"] = config.Url;
                start.Environment["QPN_AI_MODEL"] = config.Model;
            }
        }
        _process = Process.Start(start) ?? throw new InvalidOperationException("Không khởi động được tool sửa QPN.");

        try
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                if (_process.HasExited)
                {
                    throw new InvalidOperationException($"Tool sửa QPN đã thoát (mã {_process.ExitCode}).");
                }

                try
                {
                    using var response = await _http.GetAsync(new Uri(uri, "api/health"), ct);
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        return uri;
                    }
                }
                catch (HttpRequestException)
                {
                    // Backend is still starting.
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Backend is still starting.
                }

                await Task.Delay(150, ct);
            }

            throw new TimeoutException("Tool sửa QPN không phản hồi trong 15 giây.");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private static int ReserveAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public void Stop()
    {
        if (_process is null)
        {
            return;
        }

        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit(3000);
        }

        _process.Dispose();
        _process = null;
    }

    public void Dispose()
    {
        Stop();
        _http.Dispose();
    }
}
