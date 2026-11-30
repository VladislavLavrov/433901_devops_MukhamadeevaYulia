using Calculator.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Calculator.Migrations;

[DbContext(typeof(CalculatorContext))]
[Migration("20261124140000_AddCalculationRequestId")]
public sealed class AddCalculationRequestId : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "RequestId", table: "DataInputVariants", type: "char(36)", nullable: true);
        migrationBuilder.CreateIndex(
            name: "IX_DataInputVariants_RequestId", table: "DataInputVariants",
            column: "RequestId", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_DataInputVariants_RequestId", table: "DataInputVariants");
        migrationBuilder.DropColumn(name: "RequestId", table: "DataInputVariants");
    }
}
