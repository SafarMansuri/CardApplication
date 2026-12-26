using CardApplicationAPI.Data.DBContext;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CardApplicationAPI.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223110000_AddMerchantPaymentAccounts")]
    public class AddMerchantPaymentAccounts : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MerchantPaymentRoute",
                table: "CardInfo",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MerchantCommissionAmount",
                table: "CardInfo",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MerchantIsSettled",
                table: "CardInfo",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "MerchantSettledAt",
                table: "CardInfo",
                type: "datetime2",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MerchantPaymentRoute", table: "CardInfo");
            migrationBuilder.DropColumn(name: "MerchantCommissionAmount", table: "CardInfo");
            migrationBuilder.DropColumn(name: "MerchantIsSettled", table: "CardInfo");
            migrationBuilder.DropColumn(name: "MerchantSettledAt", table: "CardInfo");
        }
    }
}
