namespace CoffeBotAPI.Model
{
    using System.ComponentModel.DataAnnotations;

    public class OrderSession
    {
        [Key]
        public int Id { get; set; }

        public DateTime StartedAt { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;
        public DateTime Date { get; set; }

        public List<Orders> Orders { get; set; } = new();
    }
}