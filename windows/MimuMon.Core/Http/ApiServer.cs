using System.Net;
using System.Text;
using System.Text.Json;
using MimuMon.Core.Config;
using MimuMon.Core.Json;
using MimuMon.Core.Models;
using MimuMon.Core.Sampling;

namespace MimuMon.Core.Http;

public sealed class ApiServer : IAsyncDisposable
{
    private readonly SystemSampler _sampler = new();
    private readonly StatsCache _cache = new();
    private readonly RateLimiter _limiter;
    private readonly object _configLock = new();
    private AppConfig _config;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public ApiServer(AppConfig config)
    {
        _config = config;
        _config.Normalize();
        _limiter = new RateLimiter(_config.RateLimitPerSec, _config.RateLimitBurst);
    }

    public void UpdateConfig(AppConfig config)
    {
        lock (_configLock)
        {
            _config = config;
            _config.Normalize();
            _limiter.Update(_config.RateLimitPerSec, _config.RateLimitBurst);
        }
    }

    public AppConfig CurrentConfig
    {
        get
        {
            lock (_configLock) return _config;
        }
    }

    public void Start()
    {
        if (_listener is not null) return;

        var cfg = CurrentConfig;
        var prefix = BuildPrefix(cfg.Bind, cfg.Port);
        _listener = new HttpListener();
        _listener.Prefixes.Add(prefix);
        _listener.Start();
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { _listener?.Stop(); } catch { /* ignore */ }
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch { /* ignore */ }
        }

        _listener?.Close();
        _listener = null;
        _cts.Dispose();
        _cts = null;
        _loop = null;
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true })
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync().WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch
            {
                continue;
            }

            _ = Task.Run(() => HandleAsync(ctx), CancellationToken.None);
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        try
        {
            AddCors(ctx.Response);
            var method = ctx.Request.HttpMethod.ToUpperInvariant();
            var path = ctx.Request.Url?.AbsolutePath.TrimEnd('/') ?? "";

            if (method == "OPTIONS")
            {
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            if (method != "GET")
            {
                await WriteJsonAsync(ctx.Response, 405, "{\"error\":\"method_not_allowed\"}").ConfigureAwait(false);
                return;
            }

            if (path.Equals("/api/v1/health", StringComparison.OrdinalIgnoreCase))
            {
                var health = JsonSerializer.Serialize(new HealthResponse(), AppJsonContext.Default.HealthResponse);
                await WriteJsonAsync(ctx.Response, 200, health).ConfigureAwait(false);
                return;
            }

            if (path.Equals("/api/v1/stats", StringComparison.OrdinalIgnoreCase))
            {
                var ip = ctx.Request.RemoteEndPoint?.Address?.ToString() ?? "unknown";
                if (!_limiter.TryAcquire(ip))
                {
                    ctx.Response.Headers["Retry-After"] = "1";
                    await WriteJsonAsync(ctx.Response, 429, "{\"error\":\"rate_limited\"}").ConfigureAwait(false);
                    return;
                }

                var cfg = CurrentConfig;
                var cached = _cache.TryGet(cfg.CacheTtlMs);
                if (cached is { } hit)
                {
                    await WriteJsonAsync(ctx.Response, 200, hit.Json).ConfigureAwait(false);
                    return;
                }

                var snapshot = _sampler.Sample();
                var json = JsonSerializer.Serialize(snapshot, AppJsonContext.Default.StatsSnapshot);
                _cache.Set(snapshot, json, cfg.CacheTtlMs);
                await WriteJsonAsync(ctx.Response, 200, json).ConfigureAwait(false);
                return;
            }

            await WriteJsonAsync(ctx.Response, 404, "{\"error\":\"not_found\"}").ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await WriteJsonAsync(ctx.Response, 500, "{\"error\":\"internal\"}").ConfigureAwait(false);
            }
            catch
            {
                // ignore
            }
        }
    }

    private static void AddCors(HttpListenerResponse response)
    {
        response.Headers["Access-Control-Allow-Origin"] = "*";
        response.Headers["Access-Control-Allow-Methods"] = "GET, OPTIONS";
        response.Headers["Access-Control-Allow-Headers"] = "*";
    }

    private static async Task WriteJsonAsync(HttpListenerResponse response, int status, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentEncoding = Encoding.UTF8;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        response.Close();
    }

    public static string BuildPrefix(string bind, int port)
    {
        // HttpListener wants + or * for all interfaces; 0.0.0.0 maps to +.
        var host = bind switch
        {
            "0.0.0.0" => "+",
            "*" => "+",
            _ => bind
        };
        return $"http://{host}:{port}/";
    }
}
