using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Model;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace CoffeBotAPI.Handlers;

public class OrderHandler
{
    private readonly ITelegramBotClient _bot;
    private readonly AppDbContext _db;
    private readonly UserSessionService _sessions;

    public OrderHandler(ITelegramBotClient bot, AppDbContext db, UserSessionService sessions)
    {
        _bot = bot;
        _db = db;
        _sessions = sessions;
    }

    private async Task<bool> EnsureBarista(long userId, long chatId)
    {
        if (!await _sessions.IsBaristaAsync(userId))
        {
            await _bot.SendMessage(chatId, "❌ У вас больше нет прав баристы.");
            return false;
        }
        return true;
    }

    /* Создание заказа */
    public async Task<Orders> CreateOrderAsync(Users users, string text, long chatId)
    {
        if (users.Role == UserRole.Initial || users.Role == UserRole.Blocked)
        {
            await _bot.SendMessage(chatId,
                "⛔ Вы не можете сделать заказ. Получите доступ через QR-код.");
            return null;
        }
        var today = DateTime.UtcNow.Date;
        var session = await _db.OrderSessions.FirstOrDefaultAsync(s => s.Date == today)
                      ?? new OrderSession { Date = today, StartedAt = DateTime.UtcNow, IsActive = true };

        if (session.Id == 0)
        {
            _db.OrderSessions.Add(session);
            await _db.SaveChangesAsync();
        }

        var localNumber = (await _db.Orders
            .Where(o => o.SessionId == session.Id)
            .MaxAsync(o => (int?)o.LocalNumber)) ?? 0;
        localNumber++;

        var order = new Orders
        {
            SessionId = session.Id,
            LocalNumber = localNumber,
            UserId = users.Id,
            Text = text,
            Status = StatusOrder.New,
            CreatedAt = DateTime.UtcNow
        };

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        await _bot.SendMessage(chatId, $"☕ Ваш заказ №{localNumber} принят и ожидает подтверждения бариста.");

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("✅ Принять", $"confirm_{order.Id}"),
                InlineKeyboardButton.WithCallbackData("❌ Отклонить", $"reject_{order.Id}")
            }
        });

        var baristas = await _db.Users.Where(u => u.Role == UserRole.Barista).ToListAsync();
        foreach (var b in baristas)
        {
            try
            {
                var sent = await _bot.SendMessage(
                    b.TelegramId,
                    $"🆕 Новый заказ №{order.LocalNumber} (от @{users.Username}): {order.Text}",
                    replyMarkup: keyboard);

                _db.OrderMessages.Add(new OrderMessage
                {
                    OrderId = order.Id,
                    MessageId = sent.MessageId,
                    ChatId = b.TelegramId
                });
            }
            catch { }
        }

        await _db.SaveChangesAsync();
        return order;
    }

    /* Список заказов */
    public async Task ShowOrdersForBarista(Message? msg = null, CallbackQuery? cb = null)
    {
        var userId = cb?.From.Id ?? msg?.From?.Id ?? 0;
        var chatId = cb?.Message?.Chat.Id ?? msg?.Chat.Id ?? 0;

        if (userId == 0 || chatId == 0) return;
        if (!await EnsureBarista(userId, chatId)) return;

        var orders = await _db.Orders
            .Include(order => order.User)
            .Where(orders => orders.Status == StatusOrder.New || orders.Status == StatusOrder.Inprogress)
            .OrderBy(orders => orders.LocalNumber)
            .ToListAsync();

        if (!orders.Any())
        {
            await _bot.SendMessage(chatId, "📭 Нет активных заказов.");
            if (cb != null) await _bot.AnswerCallbackQuery(cb.Id);
            return;
        }

        foreach (var order in orders)
        {
            var buttons = order.Status == StatusOrder.New
                ? new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✅ Подтвердить", $"confirm_{order.Id}"),
                        InlineKeyboardButton.WithCallbackData("❌ Отклонить", $"reject_{order.Id}")
                    }
                }
                : new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("☕ Готов", $"done_{order.Id}")
                    }
                };

            var username = string.IsNullOrEmpty(order.User?.Username)
                ? "неизвестно"
                : $"@{order.User.Username}";

            var sent = await _bot.SendMessage(
                chatId,
                $"📝 Заказ №{order.LocalNumber} (ID: {order.Id}) от {username}\n" +
                $"Заказ: {order.Text}\n" +
                $"Статус: {order.Status}",
                replyMarkup: new InlineKeyboardMarkup(buttons));

            _db.OrderMessages.Add(new OrderMessage
            {
                OrderId = order.Id,
                MessageId = sent.MessageId,
                ChatId = chatId
            });
        }

        await _db.SaveChangesAsync();
        if (cb != null) await _bot.AnswerCallbackQuery(cb.Id);
    }

    /* Подтверждение */
    public async Task ConfirmOrderAsync(int id, CallbackQuery cb)
    {
        if (!await EnsureBarista(cb.From.Id, cb.Message.Chat.Id)) return;

        var orders = await _db.Orders.Include(orders => orders. User).FirstOrDefaultAsync(o => o.Id == id);
        if (orders is null || orders.Status != StatusOrder.New) return;

        orders.Status = StatusOrder.Inprogress;
        await _db.SaveChangesAsync();

        await _bot.AnswerCallbackQuery(cb.Id, $"Заказ №{orders.LocalNumber} принят.");

        await _bot.EditMessageReplyMarkup(
            cb.Message.Chat.Id,
            cb.Message.MessageId,
            new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("☕ Готово", $"done_{orders.Id}") }
            }));

        try
        {
            await _bot.SendMessage(orders.User.TelegramId, $"✅ Ваш заказ №{orders.LocalNumber} принят в работу.");
        }
        catch { }
    }

    /* Запрос причины отказа */
    public async Task AskRejectionReasonAsync(int id, CallbackQuery cb, UserSessionService sessions)
    {
        if (!await EnsureBarista(cb.From.Id, cb.Message.Chat.Id)) return;

        var o = await _db.Orders.FindAsync(id);
        if (o is null || o.Status != StatusOrder.New) return;

        await _bot.AnswerCallbackQuery(cb.Id);
        sessions.MarkAwaitingRejectionReason(cb.From.Id, id);

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("❌ Без причины", $"noreason_{id}") }
        });

        var sent = await _bot.SendMessage(cb.Message.Chat.Id,
            $"Хотите указать причину отказа для заказа №{o.LocalNumber}? (Можно ввести текст или нажать кнопку)",
            replyMarkup: keyboard);

        _db.OrderMessages.Add(new OrderMessage
        {
            OrderId = o.Id,
            MessageId = sent.MessageId,
            ChatId = cb.Message.Chat.Id
        });
        await _db.SaveChangesAsync();
    }

    /* Финализация отказа */
    public async Task FinalizeRejectionAsync(int orderId, string? reason, long chatId)
    {
        var o = await _db.Orders.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == orderId);
        if (o is null || o.Status != StatusOrder.New) return;

        o.Status = StatusOrder.Cancelled;
        await _db.SaveChangesAsync();

        var msgs = await _db.OrderMessages.Where(m => m.OrderId == orderId).ToListAsync();
        foreach (var m in msgs)
        {
            try { await _bot.DeleteMessage(m.ChatId, m.MessageId); } catch { }
        }
        _db.OrderMessages.RemoveRange(msgs);
        await _db.SaveChangesAsync();

        await _bot.SendMessage(chatId,
            reason == null
                ? $"Вы отклонили заказ №{o.LocalNumber} (без причины)."
                : $"Вы отклонили заказ №{o.LocalNumber}. Причина: {reason}");

        try
        {
            await _bot.SendMessage(o.User.TelegramId,
                reason == null
                    ? $"❌ Ваш заказ №{o.LocalNumber} был отклонён баристой."
                    : $"❌ Ваш заказ №{o.LocalNumber} был отклонён. Причина: {reason}");
        }
        catch { }
    }

    /* Заказ готов */
    public async Task MarkOrderDoneAsync(int id, CallbackQuery cb)
    {
        if (!await EnsureBarista(cb.From.Id, cb.Message.Chat.Id)) return;

        var o = await _db.Orders.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == id);
        if (o is null || o.Status != StatusOrder.Inprogress) return;

        o.Status = StatusOrder.Done;
        await _db.SaveChangesAsync();

        await _bot.AnswerCallbackQuery(cb.Id, $"Заказ №{o.LocalNumber} отмечен как готов.");
        await _bot.EditMessageReplyMarkup(
            cb.Message.Chat.Id,
            cb.Message.MessageId,
            new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("✅ Выдан", $"complete_{o.Id}") }
            }));

        try
        {
            await _bot.SendMessage(o.User.TelegramId,
                $"☕ Ваш заказ №{o.LocalNumber} готов! Заберите у стойки.");
        }
        catch { }
    }

    /* Завершение (выдан клиенту) */
    public async Task MarkOrderCompletedAsync(int id, CallbackQuery cb)
    {
        if (!await EnsureBarista(cb.From.Id, cb.Message.Chat.Id)) return;

        var o = await _db.Orders.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == id);
        if (o is null || o.Status != StatusOrder.Done) return;

        o.Status = StatusOrder.Completed;
        await _db.SaveChangesAsync();

        var msgs = await _db.OrderMessages.Where(m => m.OrderId == id).ToListAsync();
        foreach (var m in msgs)
        {
            try { await _bot.DeleteMessage(m.ChatId, m.MessageId); } catch { }
        }
        _db.OrderMessages.RemoveRange(msgs);
        await _db.SaveChangesAsync();

        await _bot.SendMessage(cb.Message.Chat.Id,
            $"✅ Заказ №{o.LocalNumber} (от @{o.User.Username}) — *Выдан*.\nСостав: {o.Text}",
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown);

        await _bot.AnswerCallbackQuery(cb.Id, "Заказ отмечен как выдан.");
    }
}
