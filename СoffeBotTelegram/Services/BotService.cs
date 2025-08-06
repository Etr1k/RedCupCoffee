using CoffeBotAPI.Data;
using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Handlers;
using CoffeBotAPI.Model;
using CoffeeBot.Telegram.Handlers;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Microsoft.EntityFrameworkCore;

public class BotService
{
    private readonly ITelegramBotClient _bot;
    private readonly IEnumerable<IMessageHandler> _handlers;
    private readonly AppDbContext _db;
    private readonly UserSessionService _sessions;

    public BotService(ITelegramBotClient bot, IEnumerable<IMessageHandler> handlers,
        AppDbContext db, UserSessionService sessions)
    {
        _bot = bot;
        _handlers = handlers;
        _db = db;
        _sessions = sessions;
    }

    public async Task StartAsync(CancellationToken token = default)
    {
        var opts = new ReceiverOptions { AllowedUpdates = Array.Empty<UpdateType>() };
        _bot.StartReceiving(OnUpdate, OnError, opts, token);
        var me = await _bot.GetMe(token);
        Console.WriteLine($"Bot started: @{me.Username}");
        await Task.Delay(-1, token);
    }

    private async Task OnUpdate(ITelegramBotClient bot, Update upd, CancellationToken ct)
    {
        if (upd.Type == UpdateType.CallbackQuery && upd.CallbackQuery is { } callback)
        {
            foreach (var handler in _handlers)
            {
                if (handler.CanHandle(callback))
                    await handler.HandleAsync(callback);
            }
            return;
        }

        if (upd.Type == UpdateType.Message && upd.Message is { } msg)
        {
            var role = await _sessions.GetOrLoadRoleAsync(msg.From.Id);

            IEnumerable<IMessageHandler> handlersForRole = role switch
            {
                UserRole.Owner   => _handlers.Where(h => h is OwnerHandler),
                UserRole.Barista => _handlers.Where(h => h is BaristaHandler),
                _                => _handlers.Where(h => h is ClientHandler)
            };
           

            bool handled = false;

            foreach (var handler in handlersForRole)
            {
                if (handler.CanHandle(msg))
                {
                    await handler.HandleAsync(msg);
                    handled = true;
                }
            }

            if (!handled)
                await _bot.SendMessage(msg.Chat.Id, "❓ Команда не распознана");
        }
    }


    private Task OnError(ITelegramBotClient b, Exception ex, CancellationToken ct)
    {
        Console.WriteLine($"Error: {ex.Message}");
        return Task.CompletedTask;
    }


}
