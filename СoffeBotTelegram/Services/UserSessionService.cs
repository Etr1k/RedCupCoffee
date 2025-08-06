using System.Collections.Concurrent;
using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Model;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types;

public class UserSessionService
{
    private readonly AppDbContext _db;

    private readonly ConcurrentDictionary<long, UserRole> _userRoles = new();
    private readonly ConcurrentDictionary<long, string> _expectingInput = new();
    private readonly ConcurrentDictionary<long, bool> _waitingForMenu = new();
    private readonly ConcurrentDictionary<long, int> _awaitingRejectionReason = new();
    private readonly ConcurrentDictionary<long, List<int>> _pendingMenuMessages = new();
    public string PendingAction { get; set; } = string.Empty;
    public Dictionary<string, string> TempData { get; set; } = new();
    public UserSessionService(AppDbContext db) => _db = db;

    // --- Кэш ролей ---
    public async Task<UserRole> GetUserRoleAsync(long userId)
    {
        if (_userRoles.TryGetValue(userId, out var role))
            return role;

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.TelegramId == userId);
        if (user == null) return UserRole.Initial;

        _userRoles[userId] = user.Role;
        return user.Role;
    }

    public async Task<UserRole> GetOrLoadRoleAsync(long userId) => await GetUserRoleAsync(userId);

    public void UpdateUserRole(long userId, UserRole role) => _userRoles[userId] = role;
    public void ClearUserRole(long userId) => _userRoles.TryRemove(userId, out _);

    public async Task<bool> IsBaristaAsync(long userId)
    {
        var role = await GetUserRoleAsync(userId);
        return role == UserRole.Barista || role == UserRole.Owner;
    }

    public async Task<bool> IsOwnerAsync(long userId)
    {
        var role = await GetUserRoleAsync(userId);
        return role == UserRole.Owner;
    }

    // --- Контексты (для ввода) ---
    public void SetExpecting(long userId, string context) => _expectingInput[userId] = context;
    public string? GetExpecting(long userId) => _expectingInput.TryGetValue(userId, out var ctx) ? ctx : null;
    public void ClearExpecting(long userId) => _expectingInput.TryRemove(userId, out _);

    // --- Загрузка меню ---
    public void SetWaitingForMenu(long userId) => _waitingForMenu[userId] = true;
    public bool IsWaitingForMenu(long userId) => _waitingForMenu.TryGetValue(userId, out var waiting) && waiting;
    public void ClearWaitingForMenu(long userId) => _waitingForMenu.TryRemove(userId, out _);

    // --- Причины отказа ---
    public void MarkAwaitingRejectionReason(long userId, int orderId) => _awaitingRejectionReason[userId] = orderId;
    public bool IsAwaitingRejectionReason(long userId) => _awaitingRejectionReason.ContainsKey(userId);
    public int GetAwaitingRejectionOrderId(long userId) => _awaitingRejectionReason.TryGetValue(userId, out var id) ? id : 0;
    public void ClearAwaitingRejectionReason(long userId) => _awaitingRejectionReason.TryRemove(userId, out _);

    // --- Сообщения меню ---
    public void AddPendingMenuMessage(long userId, int messageId)
    {
        if (!_pendingMenuMessages.ContainsKey(userId))
            _pendingMenuMessages[userId] = new List<int>();
        _pendingMenuMessages[userId].Add(messageId);
    }

    public List<int> GetPendingMenuMessages(long userId) =>
        _pendingMenuMessages.TryGetValue(userId, out var list) ? list : new List<int>();

    public void ClearPendingMenuMessages(long userId) => _pendingMenuMessages.TryRemove(userId, out _);
}
