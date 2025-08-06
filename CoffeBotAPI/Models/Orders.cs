using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CoffeBotAPI.Model
{
    public enum StatusOrder
    {
        New,    
        Inprogress,
        Done,
        Cancelled,
        Completed
    };
    public class Orders
    {
        
        public int Id { get; set; }
        [Required]
        public int UserId { get; set; }
        public Users? User { get; set; }

        public string Text { get; set; }
        public StatusOrder Status { get; set; } 
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public int SessionId { get; set; }                    // 🔗 связь с OrderSession
        public int LocalNumber { get; set; }                  // 📌 номер заказа в рамках сессии

        [ForeignKey("SessionId")]
        public OrderSession? session { get; set; }

    }
}