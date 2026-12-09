using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.Config;

namespace Homely.Client.Shared.Api;

public sealed class ApiException : Exception
{
    public int StatusCode { get; }

    public ApiException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }
}

public static class BaseApiClient
{
    private static readonly HttpClient Client = new()
    {
        BaseAddress = new Uri(AppConfig.BackendUrl),
        Timeout = TimeSpan.FromSeconds(30)
    };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly SemaphoreSlim RefreshLock = new(1, 1);

    public static Task<T?> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path, null);

    public static Task<T?> PostAsync<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Post, path, body);

    public static Task<T?> PutAsync<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Put, path, body);

    public static Task<T?> PatchAsync<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Patch, path, body);

    public static Task<T?> DeleteAsync<T>(string path) => SendAsync<T>(HttpMethod.Delete, path, null);

    /// <summary>
    /// Gửi multipart/form-data (upload file). Dùng factory để có thể tạo lại nội dung khi phải retry sau refresh token.
    /// </summary>
    public static async Task<T?> PostMultipartAsync<T>(string path, Func<MultipartFormDataContent> contentFactory)
    {
        HttpRequestMessage Build()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = contentFactory() };
            if (!string.IsNullOrWhiteSpace(AuthSession.AccessToken))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AuthSession.AccessToken);
            return req;
        }

        using var req = Build();
        using var resp = await Client.SendAsync(req);
        if (resp.StatusCode == HttpStatusCode.Unauthorized && await TryRefreshTokenAsync())
        {
            using var retryReq = Build();
            using var retryResp = await Client.SendAsync(retryReq);
            return await HandleResponseAsync<T>(retryResp);
        }
        return await HandleResponseAsync<T>(resp);
    }

    public static async Task<byte[]> GetBytesAsync(string path)
    {
        using var req = BuildRequest(HttpMethod.Get, path, null);
        using var resp = await Client.SendAsync(req);
        if (resp.StatusCode == HttpStatusCode.Unauthorized && await TryRefreshTokenAsync())
        {
            using var retryReq = BuildRequest(HttpMethod.Get, path, null);
            using var retryResp = await Client.SendAsync(retryReq);
            if (!retryResp.IsSuccessStatusCode)
                throw new ApiException((int)retryResp.StatusCode, await ExtractErrorAsync(retryResp));
            return await retryResp.Content.ReadAsByteArrayAsync();
        }
        if (!resp.IsSuccessStatusCode)
            throw new ApiException((int)resp.StatusCode, await ExtractErrorAsync(resp));
        return await resp.Content.ReadAsByteArrayAsync();
    }

    private static async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body)
    {
        using var req = BuildRequest(method, path, body);
        using var resp = await Client.SendAsync(req);

        if (resp.StatusCode == HttpStatusCode.Unauthorized &&
            !path.Contains("/api/auth/login", StringComparison.OrdinalIgnoreCase) &&
            !path.Contains("/api/auth/refresh", StringComparison.OrdinalIgnoreCase) &&
            await TryRefreshTokenAsync())
        {
            using var retryReq = BuildRequest(method, path, body);
            using var retryResp = await Client.SendAsync(retryReq);
            return await HandleResponseAsync<T>(retryResp);
        }

        return await HandleResponseAsync<T>(resp);
    }

    private static HttpRequestMessage BuildRequest(HttpMethod method, string path, object? body)
    {
        var req = new HttpRequestMessage(method, path);
        if (!string.IsNullOrWhiteSpace(AuthSession.AccessToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AuthSession.AccessToken);
        }
        if (body != null)
        {
            var json = JsonSerializer.Serialize(body, JsonOpts);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return req;
    }

    private static async Task<T?> HandleResponseAsync<T>(HttpResponseMessage resp)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            throw new ApiException((int)resp.StatusCode, ParseErrorMessage(raw, (int)resp.StatusCode));
        }
        if (string.IsNullOrWhiteSpace(raw))
        {
            return default;
        }
        return JsonSerializer.Deserialize<T>(raw, JsonOpts);
    }

    private static async Task<bool> TryRefreshTokenAsync()
    {
        if (string.IsNullOrWhiteSpace(AuthSession.RefreshToken))
            return false;

        await RefreshLock.WaitAsync();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
            {
                Content = JsonContent.Create(new { refresh_token = AuthSession.RefreshToken })
            };
            using var resp = await Client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                AuthSession.Clear();
                return false;
            }
            var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            var root = doc.RootElement;
            var newAccess = root.GetProperty("access_token").GetString() ?? string.Empty;
            var newRefresh = root.GetProperty("refresh_token").GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(newAccess))
                return false;

            AuthSession.UpdateTokens(newAccess, newRefresh);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            RefreshLock.Release();
        }
    }

    private static async Task<string> ExtractErrorAsync(HttpResponseMessage resp)
    {
        var raw = await resp.Content.ReadAsStringAsync();
        return ParseErrorMessage(raw, (int)resp.StatusCode);
    }

    private static string ParseErrorMessage(string raw, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return $"Lỗi HTTP {statusCode}";
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("detail", out var detail))
                return detail.ValueKind == JsonValueKind.String ? detail.GetString() ?? raw : detail.ToString();
            if (root.TryGetProperty("message", out var msg))
                return msg.GetString() ?? raw;
        }
        catch
        {
            // Ignore non-JSON error bodies
        }
        return raw;
    }
}
