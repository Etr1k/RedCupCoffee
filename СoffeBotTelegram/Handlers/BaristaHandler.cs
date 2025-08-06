using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Handlers;
using CoffeBotAPI.Model;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types;

using Telegram.Bot.Types.ReplyMarkups;

namespace CoffeeBot.Telegram.Handlers;

public class BaristaHandler : IMessageHandler
{
    private readonly ITelegramBotClient _bot;
    private readonly AppDbContext _db;
    private readonly UserSessionService _sessions;
    private readonly OrderHandler _orders;

    public BaristaHandler(ITelegramBotClient bot, AppDbContext db, UserSessionService sessions, OrderHandler orders)
    {
        _bot = bot;
        _db = db;
        _sessions = sessions;
        _orders = orders;
    }

    public bool CanHandle(Message msg)
    {
        if (msg.Text == null && msg.Photo == null) return false;
Console.WriteLine($"CanHandle: IsWaitingForMenu={_sessions.IsWaitingForMenu(msg.From.Id)}, PhotoCount={msg.Photo?.Length}");
        // Разрешаем: 
        // - если /start и он бариста (или владелец)
        // - если ждем причину отклонения
        // - если отправил фото (меню)
        // - если в состоянии загрузки меню
        return (msg.Text == "/start") ||
               _sessions.IsAwaitingRejectionReason(msg.From.Id) ||
               (msg.Photo != null && msg.Photo.Length > 0) &&
               _sessions.IsWaitingForMenu(msg.From.Id) || 
               _sessions.GetExpecting(msg.From.Id) is "block_user" or "unblock_user";
        
        
    }   

    public async Task HandleAsync(Message msg)
    {
        var userId = msg.From.Id;
        var chatId = msg.Chat.Id;

        // Проверяем роль через кэш
        if (!await _sessions.IsBaristaAsync(userId))
            return; // если не бариста и не владелец — не обрабатываем

        // Если ожидаем причину отклонения
        if (_sessions.IsAwaitingRejectionReason(userId))
        {
            var orderId = _sessions.GetAwaitingRejectionOrderId(userId);
            _sessions.ClearAwaitingRejectionReason(userId);

            var reason = string.IsNullOrWhiteSpace(msg.Text) ? null : msg.Text;
            await _orders.FinalizeRejectionAsync(orderId, reason, chatId);
            return;
        }

        // Команда /start (главное меню баристы)
        if (msg.Text == "/start")
        {
            var buttons = new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("📄 Все заказы", "barista_view_orders") },
                new[] { InlineKeyboardButton.WithCallbackData("📸 Загрузить меню", "barista_upload_menu") },
                new[] { InlineKeyboardButton.WithCallbackData("📋 Посмотреть меню", "barista_view_menu") },
                new[] { InlineKeyboardButton.WithCallbackData("➕ Заблокировать клиента", "barista_block_client") },
                new[] { InlineKeyboardButton.WithCallbackData("➖ Разблокировать клиента", "barista_unblock_client") },
                new[] { InlineKeyboardButton.WithCallbackData("📋 Список заблокированных", "barista_view_blocked") }        
            });

            await _bot.SendMessage(chatId, "☕ Привет, бариста! Вот ваши функции:", replyMarkup: buttons);
            return;
        }

        // Загрузка фото меню
        if (_sessions.IsWaitingForMenu(userId) && msg.Photo?.Any() == true)
        {
            var bestPhoto = msg.Photo.Last();

            _db.MenuPhotos.Add(new MenuPhoto
            {
                FileId = bestPhoto.FileId,
                FileUniqueId = bestPhoto.FileUniqueId,
                Width = bestPhoto.Width,
                Height = bestPhoto.Height,
                UploadedAt = DateTime.UtcNow,
                IsTemp = true
            });
            await _db.SaveChangesAsync();

            var buttons = new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("✅ Сохранить меню", "barista_save_menu") },
                new[] { InlineKeyboardButton.WithCallbackData("❌ Отменить", "barista_cancel_menu") }
            });

            var notif = await _bot.SendMessage(chatId,
                "📸 Фото добавлено. Отправьте ещё или выберите действие:", replyMarkup: buttons);

            _sessions.AddPendingMenuMessage(userId, notif.MessageId);
            return;
        }
        var ctx = _sessions.GetExpecting(userId);
        if (ctx == "block_user" && !string.IsNullOrWhiteSpace(msg.Text))
        {
            _sessions.ClearExpecting(userId);

            var username = msg.Text.TrimStart('@');
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == username);
            if (user == null)
            {
                await _bot.SendMessage(chatId, $"❌ Пользователь @{username} не найден.");
                return;
            }

            user.Role = UserRole.Blocked;
            await _db.SaveChangesAsync();

            await _bot.SendMessage(chatId, $"🚫 Пользователь @{username} добавлен в чёрный список.");
            return;
        }

        if (ctx == "unblock_user" && !string.IsNullOrWhiteSpace(msg.Text))
        {
            _sessions.ClearExpecting(userId);

            var username = msg.Text.TrimStart('@');
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == username);
            if (user == null)
            {
                await _bot.SendMessage(chatId, $"❌ Пользователь @{username} не найден.");
                return;
            }

            if (user.Role != UserRole.Blocked)
            {
                await _bot.SendMessage(chatId, $"ℹ️ Пользователь @{username} не заблокирован.");
                return;
            }

            user.Role = UserRole.Approved;
            await _db.SaveChangesAsync();

            await _bot.SendMessage(chatId, $"✅ Пользователь @{username} удалён из чёрного списка.");
            return;
        }

    }

    public bool CanHandle(CallbackQuery query)
    {
        return query.Data?.StartsWith("confirm_") == true ||
               query.Data?.StartsWith("reject_") == true ||
               query.Data?.StartsWith("done_") == true ||
               query.Data?.StartsWith("complete_") == true ||
               query.Data?.StartsWith("noreason_") == true ||
               query.Data == "barista_view_orders" ||
               query.Data == "barista_upload_menu" ||
               query.Data == "barista_view_menu" ||
               query.Data == "barista_save_menu" ||
               query.Data == "barista_cancel_menu" ||
               query.Data == "barista_block_client" ||
               query.Data == "barista_unblock_client" ||
               query.Data == "barista_view_blocked";
    }
 
    public async Task HandleAsync(CallbackQuery query)
    {
        var chatId = query.Message.Chat.Id;
        var userId = query.From.Id;

        // Проверяем роль (кэш)
        if (!await _sessions.IsBaristaAsync(userId))
        {
            await _bot.AnswerCallbackQuery(query.Id, "❌ У вас больше нет прав баристы.");
            return;
        }

        // Начать загрузку меню
        if (query.Data == "barista_upload_menu")
        {
            _sessions.SetWaitingForMenu(userId);
            await _bot.AnswerCallbackQuery(query.Id);
            await _bot.SendMessage(chatId, "📸 Пожалуйста, отправляйте фото меню (можно несколько).");
            return;
        }

        // Сохранить новое меню
        if (query.Data == "barista_save_menu")
        {
            var newPhotos = await _db.MenuPhotos.Where(p => p.IsTemp).ToListAsync();

            if (!newPhotos.Any())
            {
                await _bot.AnswerCallbackQuery(query.Id, "Вы не загрузили ни одного фото!");
                return;
            }

            var oldPhotos = await _db.MenuPhotos.Where(p => !p.IsTemp).ToListAsync();
            _db.MenuPhotos.RemoveRange(oldPhotos);
            await _db.SaveChangesAsync();

            foreach (var p in newPhotos) p.IsTemp = false;
            await _db.SaveChangesAsync();

            foreach (var msgId in _sessions.GetPendingMenuMessages(userId))
            {
                await _bot.DeleteMessage(chatId, msgId);
            }
            _sessions.ClearPendingMenuMessages(userId);
            _sessions.ClearWaitingForMenu(userId);

            await _bot.SendMessage(chatId, $"✅ Меню обновлено! Загружено {newPhotos.Count} фото.");
            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }

        // Отменить загрузку меню
        if (query.Data == "barista_cancel_menu")
        {
            var tempPhotos = await _db.MenuPhotos.Where(p => p.IsTemp).ToListAsync();
            _db.MenuPhotos.RemoveRange(tempPhotos);
            await _db.SaveChangesAsync();

            foreach (var msgId in _sessions.GetPendingMenuMessages(userId))
            {
                await _bot.DeleteMessage(chatId, msgId);
            }
            _sessions.ClearPendingMenuMessages(userId);
            _sessions.ClearWaitingForMenu(userId);

            await _bot.SendMessage(chatId, "❌ Загрузка меню отменена.");
            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }

        // Посмотреть меню
        if (query.Data == "barista_view_menu")
        {
            var menuPhotos = await _db.MenuPhotos.Where(p => !p.IsTemp).ToListAsync();

            if (menuPhotos.Any())
            {
                var mediaGroup = new List<IAlbumInputMedia>();
                foreach (var photo in menuPhotos)
                {
                    mediaGroup.Add(new InputMediaPhoto(InputFile.FromFileId(photo.FileId)));
                }
                await _bot.SendMediaGroup(chatId: chatId, media: mediaGroup);
            }
            else
            {
                await _bot.SendMessage(chatId, "📭 Меню ещё не загружено.");
            }

            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }

        // Все заказы
        if (query.Data == "barista_view_orders")
        {
            await _orders.ShowOrdersForBarista(cb: query);
            return;
        }
        if (query.Data == "barista_view_blocked")
        {
            var blocked = await _db.Users
                .Where(u => u.Role == UserRole.Blocked)
                .Select(u => u.Username)
                .ToListAsync();

            var list = blocked.Any()
                ? "🚫 Заблокированные пользователи:\n" + string.Join("\n", blocked.Select(x => "• @" + x))
                : "✅ Никто не заблокирован.";

            await _bot.SendMessage(chatId, list);
            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }

        if (query.Data == "barista_block_client")
        {
            await _bot.SendMessage(chatId, "Введите username клиента (без @), чтобы заблокировать:");
            
            _sessions.SetExpecting(userId, "block_user");
            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }

        if (query.Data == "barista_unblock_client")
        {
            await _bot.SendMessage(chatId, "Введите username клиента (без @), чтобы разблокировать:");
            _sessions.SetExpecting(userId, "unblock_user");
            await _bot.AnswerCallbackQuery(query.Id);
            return;
        }


        // Работа с заказами
        if (query.Data.StartsWith("confirm_"))
            await _orders.ConfirmOrderAsync(ParseId(query.Data, "confirm_"), query);
        else if (query.Data.StartsWith("reject_"))
            await _orders.AskRejectionReasonAsync(ParseId(query.Data, "reject_"), query, _sessions);
        else if (query.Data.StartsWith("noreason_"))
        {
            var orderId = ParseId(query.Data, "noreason_");
            _sessions.ClearAwaitingRejectionReason(userId);
            await _orders.FinalizeRejectionAsync(orderId, null, chatId);
            await _bot.AnswerCallbackQuery(query.Id, "Заказ отклонён.");
        }
        else if (query.Data.StartsWith("done_"))
            await _orders.MarkOrderDoneAsync(ParseId(query.Data, "done_"), query);
        else if (query.Data.StartsWith("complete_"))
            await _orders.MarkOrderCompletedAsync(ParseId(query.Data, "complete_"), query);
    }

    private static int ParseId(string data, string prefix) =>
        int.Parse(data.Substring(prefix.Length));
}
