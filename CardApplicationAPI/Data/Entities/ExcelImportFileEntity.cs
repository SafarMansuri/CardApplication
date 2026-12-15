using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CardApplicationAPI.Data.Entities
{
    [Table("ExcelImportFiles")]
    public class ExcelImportFileEntity
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(30)]
        public string Module { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        public string OriginalFileName { get; set; } = string.Empty;

        [Required, MaxLength(150)]
        public string ContentType { get; set; } = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        public long FileSizeBytes { get; set; }

        public int RowsImported { get; set; }

        [Required, MaxLength(30)]
        public string StorageProvider { get; set; } = "SqlServer";

        [MaxLength(500)]
        public string? StorageKey { get; set; }

        public byte[]? FileContent { get; set; }

        public int UploadedByUserId { get; set; }

        [Required, MaxLength(100)]
        public string UploadedByUsername { get; set; } = string.Empty;

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    }
}
