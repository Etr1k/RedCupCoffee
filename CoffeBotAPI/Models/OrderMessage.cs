using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CoffeBotAPI.Model
{
    public class OrderMessage
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }

        [ForeignKey(nameof(OrderId))]
        public Orders Order { get; set; }

        public int MessageId { get; set; }

        public long ChatId { get; set; }
    }
}