using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Farm360.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMedicineDosePlansAndWithdrawal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The new (AnimalId, MeatSafeFrom) index serves the AnimalId foreign key. Some databases never
            // had the old single-column index, so it is dropped only when present.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_VaccinationEvents_AnimalId' AND object_id = OBJECT_ID('[app].[VaccinationEvents]')) " +
                "DROP INDEX [IX_VaccinationEvents_AnimalId] ON [app].[VaccinationEvents];");

            migrationBuilder.AddColumn<string>(
                name: "DoseBands",
                schema: "app",
                table: "VaccinationProtocolSteps",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseMethod",
                schema: "app",
                table: "VaccinationProtocolSteps",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Fixed");

            migrationBuilder.AddColumn<int>(
                name: "MeatWithdrawalDays",
                schema: "app",
                table: "VaccinationProtocolSteps",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MilkWithdrawalDays",
                schema: "app",
                table: "VaccinationProtocolSteps",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseBands",
                schema: "app",
                table: "VaccinationEvents",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseMethod",
                schema: "app",
                table: "VaccinationEvents",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Fixed");

            migrationBuilder.AddColumn<DateOnly>(
                name: "MeatSafeFrom",
                schema: "app",
                table: "VaccinationEvents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MeatWithdrawalDays",
                schema: "app",
                table: "VaccinationEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "MilkSafeFrom",
                schema: "app",
                table: "VaccinationEvents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MilkWithdrawalDays",
                schema: "app",
                table: "VaccinationEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "MeatSafeFrom",
                schema: "app",
                table: "MedicalTreatments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "MilkSafeFrom",
                schema: "app",
                table: "MedicalTreatments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DoseAmount",
                schema: "inventory",
                table: "InventoryItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseBands",
                schema: "inventory",
                table: "InventoryItems",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DoseFixedAmount",
                schema: "inventory",
                table: "InventoryItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DoseMax",
                schema: "inventory",
                table: "InventoryItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseMethod",
                schema: "inventory",
                table: "InventoryItems",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DoseMin",
                schema: "inventory",
                table: "InventoryItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DosePerKg",
                schema: "inventory",
                table: "InventoryItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoseRounding",
                schema: "inventory",
                table: "InventoryItems",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "DoseUnitLabel",
                schema: "inventory",
                table: "InventoryItems",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MeatWithdrawalDays",
                schema: "inventory",
                table: "InventoryItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MilkWithdrawalDays",
                schema: "inventory",
                table: "InventoryItems",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VaccinationEvents_Animal_MeatSafeFrom",
                schema: "app",
                table: "VaccinationEvents",
                columns: new[] { "AnimalId", "MeatSafeFrom" });

            // Existing steps and tasks with a linear "X per Y kg" rule keep dosing by weight; the rest stay Fixed.
            migrationBuilder.Sql("UPDATE [app].[VaccinationProtocolSteps] SET [DoseMethod] = 'Linear' WHERE [DoseAmount] IS NOT NULL AND [DosePerKg] IS NOT NULL;");
            migrationBuilder.Sql("UPDATE [app].[VaccinationEvents] SET [DoseMethod] = 'Linear' WHERE [DoseAmount] IS NOT NULL AND [DosePerKg] IS NOT NULL;");

            // Treatments already logged: safe dates = last dose (end date, or the start date of a finished
            // treatment) + withdrawal days. A course still running keeps no date (withheld until it ends).
            migrationBuilder.Sql(@"
UPDATE [app].[MedicalTreatments]
SET [MeatSafeFrom] = CASE WHEN [MeatWithdrawalDays] > 0 AND ([EndDate] IS NOT NULL OR [Status] <> 'Ongoing')
                          THEN DATEADD(day, [MeatWithdrawalDays], COALESCE([EndDate], [StartDate])) END,
    [MilkSafeFrom] = CASE WHEN [MilkWithdrawalDays] > 0 AND ([EndDate] IS NOT NULL OR [Status] <> 'Ongoing')
                          THEN DATEADD(day, [MilkWithdrawalDays], COALESCE([EndDate], [StartDate])) END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaccinationEvents_Animal_MeatSafeFrom",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "DoseBands",
                schema: "app",
                table: "VaccinationProtocolSteps");

            migrationBuilder.DropColumn(
                name: "DoseMethod",
                schema: "app",
                table: "VaccinationProtocolSteps");

            migrationBuilder.DropColumn(
                name: "MeatWithdrawalDays",
                schema: "app",
                table: "VaccinationProtocolSteps");

            migrationBuilder.DropColumn(
                name: "MilkWithdrawalDays",
                schema: "app",
                table: "VaccinationProtocolSteps");

            migrationBuilder.DropColumn(
                name: "DoseBands",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "DoseMethod",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "MeatSafeFrom",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "MeatWithdrawalDays",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "MilkSafeFrom",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "MilkWithdrawalDays",
                schema: "app",
                table: "VaccinationEvents");

            migrationBuilder.DropColumn(
                name: "MeatSafeFrom",
                schema: "app",
                table: "MedicalTreatments");

            migrationBuilder.DropColumn(
                name: "MilkSafeFrom",
                schema: "app",
                table: "MedicalTreatments");

            migrationBuilder.DropColumn(
                name: "DoseAmount",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseBands",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseFixedAmount",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseMax",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseMethod",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseMin",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DosePerKg",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseRounding",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DoseUnitLabel",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "MeatWithdrawalDays",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "MilkWithdrawalDays",
                schema: "inventory",
                table: "InventoryItems");

            migrationBuilder.CreateIndex(
                name: "IX_VaccinationEvents_AnimalId",
                schema: "app",
                table: "VaccinationEvents",
                column: "AnimalId");
        }
    }
}
