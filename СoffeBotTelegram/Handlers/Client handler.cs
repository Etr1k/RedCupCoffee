using CoffeBotAPI.Data;
using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Model;
using CoffeBotAPI.Handlers;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace CoffeeBot.Telegram.Handlers;

public class ClientHandler : IMessageHandler
{
    private readonly ITelegramBotClient _bot;
    private readonly AppDbContext _db;
    private readonly OrderHandler _orders;

    public ClientHandler(ITelegramBotClient bot, AppDbContext db, OrderHandler orders)
    {
        _bot = bot;
        _db = db;
        _orders = orders;
    }

    public bool CanHandle(Message msg)
    {
        if (msg.Text == null) return false;

        // Обрабатываем только команды клиента
        return msg.Text.StartsWith("/start") || msg.Text == "/menu" || msg.Text == "📋 Меню" || !string.IsNullOrEmpty(msg.Text);
    }



public async Task HandleAsync(Message msg)
{
    Console.WriteLine($"[DEBUG] HandleAsync вызван. Text={msg.Text}, UserId={msg.From.Id}");

    var chatId = msg.Chat.Id;

    // Получаем или создаём пользователя
    var user = await _db.Users.FirstOrDefaultAsync(u => u.TelegramId == msg.From.Id);
    if (user == null)
    {
        user = new Users
        {
            TelegramId = msg.From.Id,
            Username = msg.From.Username ?? $"user_{msg.From.Id}",
            Role = UserRole.Initial
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
    }

    // Если старт с аргументом (QR)
    if (msg.Text.StartsWith("/start") && msg.Text.Length > 6)
    {
        var args = msg.Text.Substring(6).Trim(); // "qr123"
        if (!string.IsNullOrEmpty(args) && args.StartsWith("qr") && user.Role == UserRole.Initial)
        {
            user.Role = UserRole.Approved;
            await _db.SaveChangesAsync();

            await _bot.SendMessage(chatId,
                "✅ Ваш доступ активирован! Теперь вы можете пользоваться ботом.");
        }
    }
    if (user.Role == UserRole.Blocked)
    {
        await _bot.SendMessage(chatId, "🚫 Ваш доступ заблокирован. Обратитесь к баристе.");
        return;
    }
    // Если всё ещё Initial (и не QR) — блокируем
    if (user.Role == UserRole.Initial)
    {
        await _bot.SendMessage(chatId,
            "⛔ У вас пока нет доступа. Отсканируйте QR у администратора для активации.");
        return;
    }
    
    // Заблокированные
    if (user.Role == UserRole.Blocked)
    {
        await _bot.SendMessage(chatId, "🚫 Вам доступ заблокирован.");
        return;
    }

    // Обработка самого /start
    if (msg.Text.StartsWith("/start"))
    {
        await _bot.SendMessage(chatId,
            $"👋 Привет, @{user.Username}!\nВы можете оформить заказ или посмотреть меню.",
            replyMarkup: new ReplyKeyboardRemove());

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("📋 Посмотреть меню", "client_view_menu") }
        });

        await _bot.SendMessage(chatId, "Выберите опцию:", replyMarkup: keyboard);
        return;
    }
    



    // Всё остальное — заказ (только Approved+)
    await _orders.CreateOrderAsync(user, msg.Text, chatId);
}


    public bool CanHandle(CallbackQuery query)
    {
        return query.Data != null && query.Data.StartsWith("client_") || query.Data == "client_view_menu";
    }
    
  
    public async Task HandleAsync(CallbackQuery query)
    {
        var chatId = query.Message.Chat.Id;
        var userId = query.From.Id;
        if (query.Data == "client_view_menu")
        {
            var menuPhotos = await _db.MenuPhotos.Where(p => !p.IsTemp).ToListAsync();

            if (menuPhotos.Any())
            {
                await _bot.SendMessage(chatId, "📋 Актуальное меню:");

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
    }
}
