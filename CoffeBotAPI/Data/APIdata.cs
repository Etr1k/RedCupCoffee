using Microsoft.EntityFrameworkCore;

using CoffeBotAPI.Model;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CoffeBotAPI.Data.APIdata
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Users> Users { get; set; }
        public DbSet<Orders> Orders { get; set; }
        public DbSet<OrderSession> OrderSessions { get; set; } 
        public DbSet<OrderMessage> OrderMessages { get; set; }

        public DbSet<MenuPhoto> MenuPhotos { get; set; }
        
        public DbSet<BaristaNotification> BaristaNotifications { get; set; }

        
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var converter = new EnumToStringConverter<UserRole>();

            modelBuilder.Entity<Users>()
                .Property(u => u.Role)
                .HasConversion(converter)       // Хранить как строку
                .HasDefaultValue(UserRole.Initial) // По умолчанию Initial
                .IsRequired();                  // Запретить NULL
            base.OnModelCreating(modelBuilder);
            
            modelBuilder.Entity<Orders>()
                .Property(o => o.Status)
                .HasConversion<string>();
        }
    }
}