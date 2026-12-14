namespace ReptileMarket.Frontend.Services
{
    public class AccountState
    {
        private readonly MarketplaceApi _api;
        private readonly AuthSession _session;
        private readonly SemaphoreSlim _restoreGate = new(1, 1);

        public AccountState(MarketplaceApi api, AuthSession session)
        {
            _api = api;
            _session = session;
        }

        public bool IsLoggedIn { get; private set; }

        public string DisplayName { get; private set; } = string.Empty;

        public string AccessToken { get; private set; } = string.Empty;
        public string Email { get; private set; } = string.Empty;
        public string Username { get; private set; } = string.Empty;
        public string City { get; private set; } = string.Empty;
        public string Bio { get; private set; } = string.Empty;
        public string? PhotoUrl { get; private set; }
        public int SellerId { get; private set; }

        public event Action? Changed;

        public async Task LoginAsync(string username, string password)
        {
            var token = await _api.LoginAsync(username, password);
            await _session.SaveAsync(token);
            var user = await _api.GetMeAsync(token.Access);
            SetSession(user, token.Access);
        }

        public async Task RegisterAsync(string displayName, string username, string email, string password)
        {
            var user = await _api.RegisterAsync(new RegisterRequest
            {
                Username = username,
                Email = email,
                FirstName = displayName,
                Password = password
            });
            var token = await _api.LoginAsync(username, password);
            await _session.SaveAsync(token);
            SetSession(user, token.Access);
        }

        public async Task<bool> RestoreSessionAsync()
        {
            if (IsLoggedIn) return true;
            await _restoreGate.WaitAsync();
            try
            {
                if (IsLoggedIn) return true;
                var accessToken = await _session.RestoreAsync();
                if (string.IsNullOrWhiteSpace(accessToken)) return false;
                try
                {
                    SetSession(await _api.GetMeAsync(accessToken), accessToken);
                    return true;
                }
                catch (Exception ex) when (ex is MarketplaceApiException or HttpRequestException)
                {
                    await _session.ClearAsync();
                    return false;
                }
            }
            finally
            {
                _restoreGate.Release();
            }
        }

        private void SetSession(UserDto user, string accessToken)
        {
            AccessToken = accessToken;
            IsLoggedIn = true;
            Username = user.Username;
            Email = user.Email ?? string.Empty;
            SellerId = user.Id;
            DisplayName = string.IsNullOrWhiteSpace(user.FirstName) ? user.Username : user.FirstName;
            City = user.City;
            Bio = user.Bio;
            PhotoUrl = user.Photo;
            Changed?.Invoke();
        }

        public void SetName(string name)
        {
            DisplayName = name;
            Changed?.Invoke();
        }

        public async Task UpdateProfileAsync(string name, string city, string bio, string? photoData, bool removePhoto)
        {
            var user = await _api.UpdateMeAsync(name, city, bio, photoData, removePhoto, AccessToken);
            DisplayName = string.IsNullOrWhiteSpace(user.FirstName) ? user.Username : user.FirstName;
            City = user.City;
            Bio = user.Bio;
            PhotoUrl = user.Photo;
            Changed?.Invoke();
        }

        public async Task LogoutAsync()
        {
            await _session.ClearAsync();
            IsLoggedIn = false;
            AccessToken = string.Empty;
            Username = string.Empty;
            Email = string.Empty;
            SellerId = 0;
            DisplayName = string.Empty;
            City = string.Empty;
            Bio = string.Empty;
            PhotoUrl = null;
            Changed?.Invoke();
        }
    }
}
