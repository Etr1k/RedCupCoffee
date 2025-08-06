namespace CoffeBotAPI.Model
{
    using System.ComponentModel.DataAnnotations;
    public enum UserRole
    {
        Initial,
        Approved,
        Barista,
        Owner,
        Blocked,
    };

    public class Users
    {
        public int Id { get; set; }
        [Required]
        public string Username { get; set; }
        public long TelegramId { get; set; }
            
        public UserRole Role { get; set; } = UserRole.Initial;

        public List<Orders> Orders { get; set; } = new();
    }
}