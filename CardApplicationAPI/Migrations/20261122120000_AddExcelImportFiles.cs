using CardApplicationAPI.Data.DBContext;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CardApplicationAPI.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261122120000_AddExcelImportFiles")]
    public class AddExcelImportFiles : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExcelImportFiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Module = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    RowsImported = table.Column<int>(type: "int", nullable: false),
                    StorageProvider = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FileContent = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    UploadedByUserId = table.Column<int>(type: "int", nullable: false),
                    UploadedByUsername = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExcelImportFiles", x => x.Id);
                    table.CheckConstraint("CK_ExcelImportFiles_FileSizeBytes", "[FileSizeBytes] > 0");
                    table.CheckConstraint("CK_ExcelImportFiles_Module", "[Module] IN ('CardInfo', 'StockItem')");
                    table.CheckConstraint("CK_ExcelImportFiles_RowsImported", "[RowsImported] > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExcelImportFiles_Module_UploadedAt",
                table: "ExcelImportFiles",
                columns: new[] { "Module", "UploadedAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ExcelImportFiles");
        }
    }
}
