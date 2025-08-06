using CoffeBotAPI.Data;
using CoffeBotAPI.Data.APIdata;
using CoffeBotAPI.Handlers;
using CoffeeBot.Telegram.Handlers;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql("Host=localhost;Database=coffeebot;Username=postgres;Password=1234"));

builder.Services.AddSingleton<ITelegramBotClient>(
    new TelegramBotClient("8085652127:AAHUR1d5yoIEo3i9rwKcAHPmDWvkL2V-1bw"));

// Основные сервисы
builder.Services.AddScoped<OrderService>(); 
builder.Services.AddScoped<UserSessionService>();
builder.Services.AddScoped<OrderHandler>();
builder.Services.AddScoped<OwnerHandler>();
builder.Services.AddScoped<BaristaHandler>();
builder.Services.AddScoped<ClientHandler>();
builder.Services.AddScoped<BotService>();
builder.Services.AddHostedService<StartupService>();
builder.Services.AddHostedService<PostgresListenerService>();


// Обработчики сообщений
builder.Services.AddScoped<IMessageHandler, ClientHandler>();
builder.Services.AddScoped<IMessageHandler, BaristaHandler>();
builder.Services.AddScoped<IMessageHandler, OwnerHandler>();

var app = builder.Build();

// Инициализация кэша барист
using (var scope = app.Services.CreateScope())
{
    var sessions = scope.ServiceProvider.GetRequiredService<UserSessionService>();
}

app.Run();