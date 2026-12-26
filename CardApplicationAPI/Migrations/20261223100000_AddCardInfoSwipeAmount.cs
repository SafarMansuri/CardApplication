using CardApplicationAPI.Data.DBContext;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CardApplicationAPI.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223100000_AddCardInfoSwipeAmount")]
    public class AddCardInfoSwipeAmount : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SwipeAmount",
                table: "CardInfo",
                type: "decimal(18,2)",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SwipeAmount",
                table: "CardInfo");
        }
    }
}
