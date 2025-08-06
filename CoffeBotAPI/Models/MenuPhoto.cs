using System.ComponentModel.DataAnnotations;

namespace CoffeBotAPI.Model
{
    public class MenuPhoto
    {
        [Key]
        public int Id { get; set; }

        public string FileId { get; set; }

        public string FileUniqueId { get; set; }   // ✅ Добавить

        public int Width { get; set; }             // ✅ Добавить

        public int Height { get; set; }            // ✅ Добавить

        public int FileSize { get; set; }          // ✅ Добавить

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

        public bool IsTemp { get; set; } = true;   // ✅ Добавить (временно перед подтверждением)
    }
}