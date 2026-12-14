namespace ReptileMarket.Frontend.Services
{
    public record ChatMessage(int Id, bool FromMe, string Text, DateTime Time);

    public record Chat(int Id, string SellerName, string Species, List<ChatMessage> Messages, int ProductId, int UnreadCount);

    public class ChatStore
    {
        private readonly MarketplaceApi _api;
        private readonly AccountState _account;

        public ChatStore(MarketplaceApi api, AccountState account)
        {
            _api = api;
            _account = account;
        }

        public List<Chat> Chats { get; } = [];
        public int UnreadChatCount => Chats.Count(chat => chat.UnreadCount > 0);
        public string? LastError { get; private set; }
        public event Action? Changed;

        public void Clear()
        {
            Chats.Clear();
            LastError = null;
            Changed?.Invoke();
        }

        public Chat? Get(int id) => Chats.FirstOrDefault(c => c.Id == id);

        public async Task LoadChatsAsync()
        {
            LastError = null;
            try
            {
                foreach (var chat in await _api.GetChatsAsync(_account.AccessToken))
                {
                    Upsert(chat, chat.LastMessage is null ? [] : [MapMessage(chat.LastMessage)]);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException) { LastError = ex.Message; }
            Changed?.Invoke();
        }

        public async Task<Chat?> LoadChatAsync(int id)
        {
            LastError = null;
            try
            {
                var detail = await _api.GetChatAsync(id, _account.AccessToken);
                var chat = Upsert(detail.Chat, detail.Messages.Select(MapMessage).ToList());
                Changed?.Invoke();
                return chat;
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                LastError = ex.Message;
                return null;
            }
        }

        public async Task<Chat> GetOrCreateAsync(int listingId)
        {
            var dto = await _api.CreateChatAsync(listingId, _account.AccessToken);
            return await LoadChatAsync(dto.Id) ?? throw new MarketplaceApiException("Не удалось открыть чат.");
        }

        public async Task SendMessageAsync(int id, string text)
        {
            var sent = await _api.SendMessageAsync(id, text, _account.AccessToken);
            AddMessages(id, [sent], clearUnread: false);
        }

        public async Task PollMessagesAsync(int id)
        {
            var chat = Get(id);
            if (chat is null) return;
            var lastId = chat.Messages.Count == 0 ? 0 : chat.Messages.Max(message => message.Id);
            try
            {
                var messages = await _api.GetMessagesAfterAsync(id, lastId, _account.AccessToken);
                AddMessages(id, messages, clearUnread: true);
            }
            catch (Exception ex) when (ex is HttpRequestException or MarketplaceApiException)
            {
                // Retry on the next poll; a temporary network error should not stop live updates.
            }
        }

        private void AddMessages(int chatId, IEnumerable<MessageDto> newMessages, bool clearUnread)
        {
            var chat = Get(chatId);
            if (chat is null) return;
            var messages = chat.Messages.ToList();
            var existingIds = messages.Select(message => message.Id).ToHashSet();
            var additions = newMessages.Where(message => existingIds.Add(message.Id)).Select(MapMessage).ToList();
            var unreadCount = clearUnread ? 0 : chat.UnreadCount;
            if (additions.Count == 0 && unreadCount == chat.UnreadCount) return;
            messages.AddRange(additions);
            messages.Sort((left, right) => left.Id.CompareTo(right.Id));
            var updated = chat with { Messages = messages, UnreadCount = unreadCount };
            var index = Chats.FindIndex(c => c.Id == chatId);
            Chats[index] = updated;
            Changed?.Invoke();
        }

        private Chat Upsert(ChatDto dto, List<ChatMessage> messages)
        {
            var other = dto.Buyer.Id == _account.SellerId ? dto.Seller : dto.Buyer;
            var name = string.IsNullOrWhiteSpace(other.FirstName) ? other.Username : other.FirstName;
            var existing = Get(dto.Id);
            var mergedMessages = messages;
            if (existing is not null)
            {
                mergedMessages = existing.Messages.Concat(messages)
                    .GroupBy(message => message.Id)
                    .Select(group => group.First())
                    .OrderBy(message => message.Id)
                    .ToList();
            }
            var chat = new Chat(dto.Id, name, dto.Listing?.Species ?? "Объявление", mergedMessages,
                dto.Listing?.Id ?? 0, dto.UnreadCount);
            var index = Chats.FindIndex(c => c.Id == chat.Id);
            if (index < 0) Chats.Add(chat);
            else Chats[index] = chat;
            return chat;
        }

        private ChatMessage MapMessage(MessageDto dto) =>
            new(dto.Id, dto.Sender.Id == _account.SellerId, dto.Text, dto.CreatedAt.ToLocalTime());
    }

    public static class ChatFormat
    {
        public static string Time(DateTime time)
        {
            if (time.Date == DateTime.Today) return time.ToString("HH:mm");
            if (time.Date == DateTime.Today.AddDays(-1)) return "Вчера";
            return time.ToString("dd.MM.yyyy");
        }
    }
}
