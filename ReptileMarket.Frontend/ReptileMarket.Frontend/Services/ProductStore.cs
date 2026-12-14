namespace ReptileMarket.Frontend.Services
{
    public class Seller
    {
        public Seller(int id, string name, string city, string bio, int joined)
        {
            Id = id;
            Name = name;
            City = city;
            Bio = bio;
            Joined = joined;
        }

        public int Id { get; init; }
        public string Name { get; set; }
        public string City { get; set; }
        public string Bio { get; set; }
        public int Joined { get; init; }
        public string? PhotoUrl { get; set; }
    }

    public record DemoProduct(int Id, string Species, string Morph, int Price, string City, string Address, string Sex, string Age, string Description, DateTime HatchDate,
        string? Diet = null, string? Breeding = null, string? Shipping = null, string? Exchange = null, string? Weight = null, DateTime? Published = null, int SellerId = 0, string? PhotoUrl = null, int PhotoCount = 0);

    public class ProductStore
    {
        private readonly MarketplaceApi _api;
        private readonly AccountState _account;
        private readonly HashSet<int> _favorites = [];

        public ProductStore(MarketplaceApi api, AccountState account)
        {
            _api = api;
            _account = account;
        }

        public List<Seller> Sellers { get; } = [];
        public List<DemoProduct> Products { get; } = [];
        public string? LastError { get; private set; }
        public event Action? Changed;

        public void SetError(string message)
        {
            LastError = message;
            Changed?.Invoke();
        }

        public int FavoriteCount => Products.Count(p => _favorites.Contains(p.Id));
        public bool IsFavorite(int id) => _favorites.Contains(id);
        public List<DemoProduct> GetFavorites() => Products.Where(p => _favorites.Contains(p.Id)).ToList();
        public DemoProduct? Get(int id) => Products.FirstOrDefault(p => p.Id == id);
        public Seller? GetSeller(int id) => Sellers.FirstOrDefault(s => s.Id == id);
        public List<DemoProduct> GetBySeller(int sellerId) => Products.Where(p => p.SellerId == sellerId).ToList();
        public DemoProduct? GetBySpecies(string species) => Products.FirstOrDefault(p => p.Species == species && p.PhotoUrl is not null);

        public async Task LoadListingsAsync()
        {
            LastError = null;
            try
            {
                var listings = await _api.GetAllListingsAsync(_account.IsLoggedIn ? _account.AccessToken : null);
                Products.Clear();
                Sellers.Clear();
                _favorites.Clear();
                foreach (var listing in listings)
                {
                    AddOrUpdate(listing);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                LastError = ex is HttpRequestException
                    ? "Не удалось подключиться к серверу. Проверьте, что backend запущен."
                    : ex.Message;
                Products.Clear();
                Sellers.Clear();
                _favorites.Clear();
            }
            Changed?.Invoke();
        }

        public async Task LoadListingAsync(int id)
        {
            LastError = null;
            try
            {
                AddOrUpdate(await _api.GetListingAsync(id, _account.IsLoggedIn ? _account.AccessToken : null));
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                LastError = ex is HttpRequestException
                    ? "Не удалось подключиться к серверу. Проверьте, что backend запущен."
                    : ex.Message;
            }
            Changed?.Invoke();
        }

        public async Task LoadMyListingsAsync()
        {
            LastError = null;
            try
            {
                var response = await _api.GetMyListingsAsync(_account.AccessToken);
                Products.Clear();
                foreach (var listing in response)
                {
                    AddOrUpdate(listing);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                LastError = ex is HttpRequestException
                    ? "Не удалось подключиться к серверу. Проверьте, что backend запущен."
                    : ex.Message;
                Products.Clear();
            }
            Changed?.Invoke();
        }

        public async Task LoadSellerAsync(int sellerId)
        {
            LastError = null;
            try
            {
                var user = await _api.GetSellerAsync(sellerId);
                SetSeller(user);
                var listings = await _api.GetSellerListingsAsync(sellerId);
                Products.RemoveAll(p => p.SellerId == sellerId);
                foreach (var listing in listings) AddOrUpdate(listing);
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                LastError = ex is HttpRequestException
                    ? "Не удалось подключиться к серверу. Проверьте, что backend запущен."
                    : ex.Message;
            }
            Changed?.Invoke();
        }

        public async Task<DemoProduct> SaveAsync(DemoProduct product, string? photoData = null)
        {
            var request = new ListingRequest
            {
                Species = product.Species,
                Morph = product.Morph,
                Price = product.Price,
                City = product.City,
                Address = product.Address,
                Sex = SexCode(product.Sex),
                HatchDate = product.HatchDate.ToString("yyyy-MM-dd"),
                Diet = product.Diet ?? "",
                Breeding = product.Breeding ?? "",
                Shipping = product.Shipping ?? "",
                Exchange = product.Exchange ?? "",
                WeightGrams = int.TryParse(product.Weight, out var weight) ? weight : null,
                Description = product.Description
            };
            var saved = product.Id == 0
                ? await _api.CreateListingAsync(request, _account.AccessToken)
                : await _api.UpdateListingAsync(product.Id, request, _account.AccessToken);
            if (!string.IsNullOrWhiteSpace(photoData))
            {
                await _api.UploadListingImageAsync(saved.Id, photoData, _account.AccessToken);
            }
            AddOrUpdate(saved);
            Changed?.Invoke();
            return ToProduct(saved);
        }

        public async Task DeleteAsync(int id)
        {
            await _api.DeleteListingAsync(id, _account.AccessToken);
            Delete(id);
        }

        public async Task ToggleFavoriteAsync(int id)
        {
            if (!_account.IsLoggedIn)
            {
                throw new MarketplaceApiException("Войдите в аккаунт, чтобы сохранять избранное.");
            }
            if (_favorites.Contains(id))
            {
                await _api.RemoveFavoriteAsync(id, _account.AccessToken);
                _favorites.Remove(id);
            }
            else
            {
                await _api.AddFavoriteAsync(id, _account.AccessToken);
                _favorites.Add(id);
            }
            Changed?.Invoke();
        }

        public async Task LoadFavoritesAsync()
        {
            _favorites.Clear();
            foreach (var favorite in await _api.GetFavoritesAsync(_account.AccessToken))
            {
                AddOrUpdate(favorite.Listing);
                _favorites.Add(favorite.Listing.Id);
            }
            Changed?.Invoke();
        }

        private void AddOrUpdate(ListingDto listing)
        {
            var product = ToProduct(listing);
            var index = Products.FindIndex(p => p.Id == product.Id);
            if (index < 0) Products.Add(product);
            else Products[index] = product;
            if (listing.IsFavorite) _favorites.Add(listing.Id);

            var user = listing.Seller;
            SetSeller(user);
        }

        private void SetSeller(UserDto user)
        {
            var seller = Sellers.FirstOrDefault(s => s.Id == user.Id);
            if (seller is null)
            {
                Sellers.Add(new Seller(user.Id, SellerName(user), user.City, user.Bio, user.DateJoined.Year)
                {
                    PhotoUrl = user.Photo
                });
            }
            else
            {
                seller.Name = SellerName(user);
                seller.City = user.City;
                seller.Bio = user.Bio;
                seller.PhotoUrl = user.Photo;
            }
        }

        private static DemoProduct ToProduct(ListingDto listing)
        {
            var hatch = listing.HatchDate?.Date ?? DateTime.Today;
            var months = listing.Age ?? Math.Max(0, (int)((DateTime.Today - hatch).TotalDays / 30.4));
            var age = listing.HatchDate is null ? "—" : listing.HatchDateApprox ? $"≈ {months} мес" : $"{months} мес";
            return new DemoProduct(listing.Id, listing.Species, listing.Morph, listing.Price, listing.City,
                listing.Address, SexLabel(listing.Sex), age, listing.Description, hatch, listing.Diet,
                listing.Breeding, listing.Shipping, listing.Exchange, listing.WeightGrams?.ToString(),
                listing.CreatedAt, listing.Seller.Id, listing.Images.OrderBy(i => i.Position).FirstOrDefault()?.Image,
                listing.Images.Count);
        }

        private static string SellerName(UserDto user) =>
            string.IsNullOrWhiteSpace(user.FirstName) ? user.Username : user.FirstName;

        private static string SexLabel(string sex) => sex switch
        {
            "male" => "Самец",
            "female" => "Самка",
            "incubation-female" => "Инкубация под самку",
            "incubation-male" => "Инкубация под самца",
            _ => "Неопределённо"
        };

        private static string SexCode(string sex) => sex switch
        {
            "Самец" => "male",
            "Самка" => "female",
            "Инкубация под самку" => "incubation-female",
            "Инкубация под самца" => "incubation-male",
            _ => "unknown"
        };

        public void Delete(int id)
        {
            Products.RemoveAll(p => p.Id == id);
            _favorites.Remove(id);
            Changed?.Invoke();
        }

        public void UpdateSellerProfile(int sellerId, string bio, string? photoUrl, string city, string name, bool removePhoto = false)
        {
            var seller = GetSeller(sellerId);
            if (seller is null) return;
            seller.Bio = bio;
            if (!string.IsNullOrWhiteSpace(name)) seller.Name = name.Trim();
            if (!string.IsNullOrWhiteSpace(city)) seller.City = city.Trim();
            if (removePhoto) seller.PhotoUrl = null;
            else if (photoUrl is not null) seller.PhotoUrl = photoUrl;
            Changed?.Invoke();
        }
    }
}
