    using CoffeBotAPI.Data;
    using CoffeBotAPI.Data.APIdata;
    using CoffeBotAPI.Model;
    using Microsoft.EntityFrameworkCore;

    public class OrderService
    {
        private readonly AppDbContext _db;

        public OrderService(AppDbContext db)
        {
            _db = db;
        }
        public async Task<OrderSession> GetOrCreateCurrentSessionAsync()
        {
            var today = DateTime.UtcNow.Date;

            // Ищем сессию на сегодняшний день
            var session = await _db.OrderSessions
                .Where(s => s.IsActive && s.StartedAt.Date == today)
                .FirstOrDefaultAsync();

            if (session == null)
            {
                // Завершаем старые активные сессии (на всякий случай)
                var oldSessions = await _db.OrderSessions
                    .Where(s => s.IsActive && s.StartedAt.Date < today)
                    .ToListAsync();

                foreach (var s in oldSessions)
                    s.IsActive = false;

                // Создаём новую сессию
                session = new OrderSession
                {
                    StartedAt = DateTime.UtcNow,
                    IsActive = true
                };

                _db.OrderSessions.Add(session);
                await _db.SaveChangesAsync();
            }

            return session;
        }

        public async Task<Orders> CreateOrderAsync(Orders order)
        {
            var session = await GetOrCreateCurrentSessionAsync();
            order.SessionId = session.Id;

            // Получаем номер в рамках сессии
            var count = await _db.Orders.CountAsync(o => o.SessionId == session.Id);
            order.LocalNumber = count + 1;
            _db.Orders.Add(order);
            await _db.SaveChangesAsync();
            return order;
        }
        public async Task EndCurrentSessionAsync()
        {
            var session = await _db.OrderSessions.FirstOrDefaultAsync(s => s.IsActive);
            if (session != null) 
            {
                session.IsActive = false;
                await _db.SaveChangesAsync();
            }
        }
        public async Task<Orders?> GetOrderByIdAsync(int orderId)
        {
            return await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
            
        }
        public async Task<List<Orders>> GetActiveOrdersAsync()
        {
            return await _db.Orders
                .Where(o => o.Status == StatusOrder.New || o.Status == StatusOrder.Inprogress)
                .ToListAsync();
        }


        public async Task<List<Orders>> GetNewOrdersAsync()
        {
            return await _db.Orders.Where(o => o.Status == StatusOrder.New).ToListAsync();
        }

        public async Task UpdateOrderStatusAsync(int orderId, string status)
        {
            var order = await _db.Orders.FindAsync(orderId);
            if (order != null)
            {
                order.Status = status switch
                {
                    "Inprogress" => StatusOrder.Inprogress,
                    "Cancelled"  => StatusOrder.Cancelled,
                    "Done"       => StatusOrder.Done,
                    "Completed"  => StatusOrder.Completed,
                    _            => StatusOrder.New
                };
                await _db.SaveChangesAsync();
            }
        }

    }
