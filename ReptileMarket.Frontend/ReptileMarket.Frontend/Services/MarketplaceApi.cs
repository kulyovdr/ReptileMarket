using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReptileMarket.Frontend.Services;

public sealed class MarketplaceApi(HttpClient http, AuthSession session)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<AuthToken> LoginAsync(string username, string password)
    {
        using var response = await http.PostAsJsonAsync("api/auth/token/", new { username, password });
        return await ReadAsync<AuthToken>(response);
    }

    public async Task<UserDto> RegisterAsync(RegisterRequest request)
    {
        using var response = await http.PostAsJsonAsync("api/auth/register/", request);
        return await ReadAsync<UserDto>(response);
    }

    public Task<UserDto> GetMeAsync(string token) => GetAsync<UserDto>("api/auth/me/", token);

    public async Task<UserDto> UpdateMeAsync(string name, string city, string bio, string? photoData, bool removePhoto, string token)
    {
        HttpRequestMessage request;
        if (!string.IsNullOrWhiteSpace(photoData))
        {
            var (mimeType, bytes) = DecodeImageData(photoData);
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(name), "first_name");
            form.Add(new StringContent(city), "city");
            form.Add(new StringContent(bio), "bio");
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            form.Add(file, "photo", $"profile{ImageExtension(mimeType)}");
            request = new HttpRequestMessage(HttpMethod.Patch, "api/auth/me/") { Content = form };
        }
        else
        {
            var profile = new Dictionary<string, object?> { ["first_name"] = name, ["city"] = city, ["bio"] = bio };
            if (removePhoto) profile["photo"] = null;
            request = new HttpRequestMessage(HttpMethod.Patch, "api/auth/me/") { Content = JsonContent.Create(profile) };
        }
        using var response = await SendAsync(request, token);
        try
        {
            return await ReadAsync<UserDto>(response);
        }
        finally
        {
            request.Dispose();
        }
    }

    public Task<UserDto> GetSellerAsync(int id) => GetAsync<UserDto>($"api/sellers/{id}/", null);

    public async Task<List<ListingDto>> GetAllListingsAsync(string? token = null)
    {
        var all = new List<ListingDto>();
        var page = 1;
        while (true)
        {
            var result = await GetAsync<PageDto<ListingDto>>($"api/listings/?page={page}", token);
            all.AddRange(result.Results);
            if (string.IsNullOrEmpty(result.Next))
            {
                return all;
            }
            page++;
        }
    }

    public async Task<List<ListingDto>> GetSellerListingsAsync(int sellerId)
    {
        var all = new List<ListingDto>();
        var page = 1;
        while (true)
        {
            var result = await GetAsync<PageDto<ListingDto>>($"api/listings/?seller={sellerId}&page={page}", null);
            all.AddRange(result.Results);
            if (string.IsNullOrEmpty(result.Next)) return all;
            page++;
        }
    }

    public Task<ListingDto> GetListingAsync(int id, string? token = null) =>
        GetAsync<ListingDto>($"api/listings/{id}/", token);

    public async Task<List<ListingDto>> GetMyListingsAsync(string token)
    {
        var all = new List<ListingDto>();
        var page = 1;
        while (true)
        {
            var result = await GetAsync<PageDto<ListingDto>>($"api/listings/mine/?page={page}", token);
            all.AddRange(result.Results);
            if (string.IsNullOrEmpty(result.Next)) return all;
            page++;
        }
    }

    public Task<ListingDto> CreateListingAsync(ListingRequest request, string token) =>
        PostAsync<ListingDto>("api/listings/", request, token);

    public Task<ListingDto> UpdateListingAsync(int id, ListingRequest request, string token) =>
        PutAsync<ListingDto>($"api/listings/{id}/", request, token);

    public async Task DeleteListingAsync(int id, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/listings/{id}/");
        using var response = await SendAsync(request, token);
        await EnsureSuccessAsync(response);
    }

    public async Task UploadListingImageAsync(int id, string dataUrl, string token)
    {
        var (mimeType, bytes) = DecodeImageData(dataUrl);
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
        form.Add(file, "image", $"listing{ImageExtension(mimeType)}");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/listings/{id}/images/") { Content = form };
        using var response = await SendAsync(request, token);
        await EnsureSuccessAsync(response);
    }

    private static (string MimeType, byte[] Bytes) DecodeImageData(string dataUrl)
    {
        var separator = dataUrl.IndexOf(',', StringComparison.Ordinal);
        var typeEnd = dataUrl.IndexOf(';');
        if (!dataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || separator < 0 || typeEnd < 0)
            throw new MarketplaceApiException("Не удалось прочитать выбранное изображение.");
        try
        {
            return (dataUrl[5..typeEnd], Convert.FromBase64String(dataUrl[(separator + 1)..]));
        }
        catch (FormatException)
        {
            throw new MarketplaceApiException("Файл изображения имеет неверный формат.");
        }
    }

    private static string ImageExtension(string mimeType) => mimeType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        _ => ".img"
    };

    public async Task AddFavoriteAsync(int id, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/listings/{id}/favorite/");
        using var response = await SendAsync(request, token);
        await EnsureSuccessAsync(response);
    }

    public async Task RemoveFavoriteAsync(int id, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/listings/{id}/favorite/");
        using var response = await SendAsync(request, token);
        await EnsureSuccessAsync(response);
    }

    public async Task<List<FavoriteDto>> GetFavoritesAsync(string token)
    {
        var all = new List<FavoriteDto>();
        var page = 1;
        while (true)
        {
            var result = await GetAsync<PageDto<FavoriteDto>>($"api/favorites/?page={page}", token);
            all.AddRange(result.Results);
            if (string.IsNullOrEmpty(result.Next)) return all;
            page++;
        }
    }

    public Task<List<ChatDto>> GetChatsAsync(string token) => GetAsync<List<ChatDto>>("api/chats/", token);

    public Task<ChatDetailDto> GetChatAsync(int id, string token) => GetAsync<ChatDetailDto>($"api/chats/{id}/", token);

    public Task<ChatDto> CreateChatAsync(int listingId, string token) =>
        PostAsync<ChatDto>("api/chats/", new { listing_id = listingId }, token);

    public Task<MessageDto> SendMessageAsync(int chatId, string text, string token) =>
        PostAsync<MessageDto>($"api/chats/{chatId}/messages/", new { text }, token);

    public Task<List<MessageDto>> GetMessagesAfterAsync(int chatId, int lastMessageId, string token) =>
        GetAsync<List<MessageDto>>($"api/chats/{chatId}/messages/?after={lastMessageId}", token);

    private async Task<T> GetAsync<T>(string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(request, token);
        return await ReadAsync<T>(response);
    }

    private async Task<T> PostAsync<T>(string path, object body, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        using var response = await SendAsync(request, token);
        return await ReadAsync<T>(response);
    }

    private async Task<T> PutAsync<T>(string path, object body, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        using var response = await SendAsync(request, token);
        return await ReadAsync<T>(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
        {
            var validToken = await session.GetValidAccessTokenAsync(token);
            if (!string.IsNullOrWhiteSpace(validToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", validToken);
            }
        }
        return await http.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions)
            ?? throw new MarketplaceApiException("Сервер вернул пустой ответ.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync();
        var message = body;
        try
        {
            using var json = JsonDocument.Parse(body);
            message = json.RootElement.TryGetProperty("detail", out var detail)
                ? detail.ToString()
                : string.Join(" ", json.RootElement.EnumerateObject().Select(p =>
                    $"{p.Name}: {p.Value.ToString()}"));
        }
        catch (JsonException)
        {
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized && string.IsNullOrWhiteSpace(message))
        {
            message = "Неверный логин или пароль.";
        }
        throw new MarketplaceApiException(string.IsNullOrWhiteSpace(message)
            ? $"Ошибка запроса ({(int)response.StatusCode})."
            : message);
    }
}

public sealed class MarketplaceApiException(string message) : Exception(message);

public sealed class AuthToken
{
    [JsonPropertyName("access")] public string Access { get; set; } = "";
    [JsonPropertyName("refresh")] public string Refresh { get; set; } = "";
}

public sealed class RegisterRequest
{
    [JsonPropertyName("username")] public string Username { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("password")] public string Password { get; set; } = "";
    [JsonPropertyName("first_name")] public string FirstName { get; set; } = "";
}

public sealed class UserDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("username")] public string Username { get; set; } = "";
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("first_name")] public string FirstName { get; set; } = "";
    [JsonPropertyName("last_name")] public string LastName { get; set; } = "";
    [JsonPropertyName("city")] public string City { get; set; } = "";
    [JsonPropertyName("bio")] public string Bio { get; set; } = "";
    [JsonPropertyName("photo")] public string? Photo { get; set; }
    [JsonPropertyName("date_joined")] public DateTime DateJoined { get; set; }
}

public sealed class PageDto<T>
{
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("next")] public string? Next { get; set; }
    [JsonPropertyName("results")] public List<T> Results { get; set; } = [];
}

public sealed class ListingDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("seller")] public UserDto Seller { get; set; } = new();
    [JsonPropertyName("species")] public string Species { get; set; } = "";
    [JsonPropertyName("morph")] public string Morph { get; set; } = "";
    [JsonPropertyName("price")] public int Price { get; set; }
    [JsonPropertyName("city")] public string City { get; set; } = "";
    [JsonPropertyName("address")] public string Address { get; set; } = "";
    [JsonPropertyName("sex")] public string Sex { get; set; } = "unknown";
    [JsonPropertyName("hatch_date")] public DateTime? HatchDate { get; set; }
    [JsonPropertyName("hatch_date_approx")] public bool HatchDateApprox { get; set; }
    [JsonPropertyName("age")] public int? Age { get; set; }
    [JsonPropertyName("diet")] public string? Diet { get; set; }
    [JsonPropertyName("breeding")] public string? Breeding { get; set; }
    [JsonPropertyName("shipping")] public string? Shipping { get; set; }
    [JsonPropertyName("exchange")] public string? Exchange { get; set; }
    [JsonPropertyName("weight_grams")] public int? WeightGrams { get; set; }
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("images")] public List<ListingImageDto> Images { get; set; } = [];
    [JsonPropertyName("status")] public string Status { get; set; } = "active";
    [JsonPropertyName("is_favorite")] public bool IsFavorite { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
}

public sealed class ListingImageDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("image")] public string Image { get; set; } = "";
    [JsonPropertyName("position")] public int Position { get; set; }
}

public sealed class ListingRequest
{
    [JsonPropertyName("species")] public string Species { get; set; } = "";
    [JsonPropertyName("morph")] public string Morph { get; set; } = "";
    [JsonPropertyName("price")] public int Price { get; set; }
    [JsonPropertyName("city")] public string City { get; set; } = "";
    [JsonPropertyName("address")] public string Address { get; set; } = "";
    [JsonPropertyName("sex")] public string Sex { get; set; } = "unknown";
    [JsonPropertyName("hatch_date")] public string? HatchDate { get; set; }
    [JsonPropertyName("hatch_date_approx")] public bool HatchDateApprox { get; set; }
    [JsonPropertyName("diet")] public string Diet { get; set; } = "";
    [JsonPropertyName("breeding")] public string Breeding { get; set; } = "";
    [JsonPropertyName("shipping")] public string Shipping { get; set; } = "";
    [JsonPropertyName("exchange")] public string Exchange { get; set; } = "";
    [JsonPropertyName("weight_grams")] public int? WeightGrams { get; set; }
    [JsonPropertyName("description")] public string Description { get; set; } = "";
}

public sealed class FavoriteDto
{
    [JsonPropertyName("listing")] public ListingDto Listing { get; set; } = new();
}

public sealed class ChatDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("buyer")] public UserDto Buyer { get; set; } = new();
    [JsonPropertyName("seller")] public UserDto Seller { get; set; } = new();
    [JsonPropertyName("listing")] public ListingDto? Listing { get; set; }
    [JsonPropertyName("last_message")] public MessageDto? LastMessage { get; set; }
    [JsonPropertyName("unread_count")] public int UnreadCount { get; set; }
}

public sealed class ChatDetailDto
{
    [JsonPropertyName("chat")] public ChatDto Chat { get; set; } = new();
    [JsonPropertyName("messages")] public List<MessageDto> Messages { get; set; } = [];
}

public sealed class MessageDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("sender")] public UserDto Sender { get; set; } = new();
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
}
