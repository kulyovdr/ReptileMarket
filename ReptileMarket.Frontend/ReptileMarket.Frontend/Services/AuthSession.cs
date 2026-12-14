using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.JSInterop;

namespace ReptileMarket.Frontend.Services;

public sealed class AuthSession(IJSRuntime js, HttpClient http)
{
    private const string AccessKey = "reptilemarket.access";
    private const string RefreshKey = "reptilemarket.refresh";
    private string? _accessToken;
    private string? _refreshToken;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task SaveAsync(AuthToken token)
    {
        _accessToken = token.Access;
        _refreshToken = token.Refresh;
        await js.InvokeVoidAsync("sessionStorage.setItem", AccessKey, token.Access);
        await js.InvokeVoidAsync("sessionStorage.setItem", RefreshKey, token.Refresh);
    }

    public async Task<string?> RestoreAsync()
    {
        await LoadFromBrowserAsync();
        return await GetValidAccessTokenAsync(_accessToken);
    }

    public async Task<string?> GetValidAccessTokenAsync(string? hint)
    {
        await _gate.WaitAsync();
        try
        {
            if (string.IsNullOrWhiteSpace(_accessToken))
            {
                _accessToken = hint;
                if (string.IsNullOrWhiteSpace(_refreshToken))
                {
                    _refreshToken = await js.InvokeAsync<string?>("sessionStorage.getItem", RefreshKey);
                }
            }

            if (!string.IsNullOrWhiteSpace(_accessToken) && !IsExpired(_accessToken))
            {
                return _accessToken;
            }

            if (string.IsNullOrWhiteSpace(_refreshToken))
            {
                return _accessToken;
            }

            using var response = await http.PostAsJsonAsync("api/auth/token/refresh/", new { refresh = _refreshToken });
            if (!response.IsSuccessStatusCode)
            {
                await ClearCoreAsync();
                return null;
            }

            var refreshed = await response.Content.ReadFromJsonAsync<RefreshResponse>();
            if (string.IsNullOrWhiteSpace(refreshed?.Access))
            {
                await ClearCoreAsync();
                return null;
            }

            _accessToken = refreshed.Access;
            if (!string.IsNullOrWhiteSpace(refreshed.Refresh)) _refreshToken = refreshed.Refresh;
            await js.InvokeVoidAsync("sessionStorage.setItem", AccessKey, _accessToken);
            if (!string.IsNullOrWhiteSpace(refreshed.Refresh))
            {
                await js.InvokeVoidAsync("sessionStorage.setItem", RefreshKey, _refreshToken);
            }
            return _accessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ClearCoreAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task LoadFromBrowserAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _accessToken ??= await js.InvokeAsync<string?>("sessionStorage.getItem", AccessKey);
            _refreshToken ??= await js.InvokeAsync<string?>("sessionStorage.getItem", RefreshKey);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ClearCoreAsync()
    {
        _accessToken = null;
        _refreshToken = null;
        await js.InvokeVoidAsync("sessionStorage.removeItem", AccessKey);
        await js.InvokeVoidAsync("sessionStorage.removeItem", RefreshKey);
    }

    private static bool IsExpired(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return true;
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
            var expires = json.RootElement.GetProperty("exp").GetInt64();
            return expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 30;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return true;
        }
    }

    private sealed class RefreshResponse
    {
        [JsonPropertyName("access")]
        public string Access { get; set; } = "";

        [JsonPropertyName("refresh")]
        public string? Refresh { get; set; }
    }
}
