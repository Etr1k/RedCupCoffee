using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Model;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace CoffeeBot.Telegram.Handlers;

public class OwnerHandler : IMessageHandler
{
    private readonly ITelegramBotClient _bot;
    private readonly AppDbContext _db;
    private readonly UserSessionService _sessions;

    private static readonly Dictionary<long, string> PendingActions = new();

    public OwnerHandler(ITelegramBotClient bot, AppDbContext db, UserSessionService sessions)
    {
        _bot = bot;
        _db = db;
        _sessions = sessions;
    }

    public bool CanHandle(Message msg)
    {
        return msg.Text == "/start" 
            || PendingActions.ContainsKey(msg.From.Id);
    }

    public async Task HandleAsync(Message msg)
    {
        var chatId = msg.Chat.Id;
        var userId = msg.From.Id;

        if (!await _sessions.IsOwnerAsync(userId))
            return;

        if (PendingActions.TryGetValue(userId, out var action))
        {
            PendingActions.Remove(userId);

            var input = msg.Text.Trim().TrimStart('@');
            var target = await _db.Users
                .FirstOrDefaultAsync(u => u.Username == input || u.TelegramId.ToString() == input);

            if (target == null)
            {
                await _bot.SendMessage(chatId, "❌ Пользователь не найден.");
                return;
            }

            if (action == "add")
            {
                target.Role = UserRole.Barista;
                _sessions.UpdateUserRole(target.TelegramId, UserRole.Barista);
                await _bot.SendMessage(chatId, $"✅ @{target.Username} назначен баристой.");
            }
            else if (action == "remove")
            {
                target.Role = UserRole.Approved;
                _sessions.UpdateUserRole(target.TelegramId, UserRole.Approved);
                await _bot.SendMessage(chatId, $"❌ @{target.Username} больше не бариста.");
            }

            await _db.SaveChangesAsync();
            return;
        }

        var buttons = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("➕ Добавить бариста", "owner_add_barista") },
            new[] { InlineKeyboardButton.WithCallbackData("➖ Удалить бариста", "owner_remove_barista") },
            new[] { InlineKeyboardButton.WithCallbackData("📋 Список барист", "owner_list_baristas") }
        });

        await _bot.SendMessage(chatId, "👑 Панель владельца:", replyMarkup: buttons);
    }

    public bool CanHandle(CallbackQuery query)
    {
        return query.Data is "owner_add_barista" or "owner_remove_barista" or "owner_list_baristas";
    }

    public async Task HandleAsync(CallbackQuery query)
    {
        var chatId = query.Message.Chat.Id;
        var userId = query.From.Id;

        if (!await _sessions.IsOwnerAsync(userId))
            return;

        if (query.Data == "owner_add_barista")
        {
            PendingActions[userId] = "add";
            await _bot.SendMessage(chatId, "Введите username пользователя (без @),чтобы назначить баристой:");
        }
        else if (query.Data == "owner_remove_barista")
        {
            PendingActions[userId] = "remove";
            await _bot.SendMessage(chatId, "Введите Введите username пользователя (без @), чтобы снять баристу:");
        }
        else if (query.Data == "owner_list_baristas")
        {
            var baristas = await _db.Users.Where(u => u.Role == UserRole.Barista).ToListAsync();
            if (!baristas.Any())
            {
                await _bot.SendMessage(chatId, "📭 Баристы пока не назначены.");
            }
            else
            {
                var list = string.Join("\n", baristas.Select(b => $"• @{b.Username} (ID: {b.TelegramId})"));
                await _bot.SendMessage(chatId, "📋 Список барист:\n" + list);
            }
        }

        await _bot.AnswerCallbackQuery(query.Id);
    }
}
