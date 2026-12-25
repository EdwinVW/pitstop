using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pitstop.WorkshopManagementEventHandler.Migrations;

/// <inheritdoc />
public partial class _20261224201243_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "customer",
            columns: table => new
            {
                customerid = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "text", nullable: true),
                telephonenumber = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customer", x => x.customerid);
            });

        migrationBuilder.CreateTable(
            name: "vehicle",
            columns: table => new
            {
                licensenumber = table.Column<string>(type: "text", nullable: false),
                brand = table.Column<string>(type: "text", nullable: true),
                type = table.Column<string>(type: "text", nullable: true),
                ownerid = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_vehicle", x => x.licensenumber);
            });

        migrationBuilder.CreateTable(
            name: "maintenancejob",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                starttime = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                endtime = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                vehiclelicensenumber = table.Column<string>(type: "text", nullable: true),
                customerid = table.Column<string>(type: "text", nullable: true),
                description = table.Column<string>(type: "text", nullable: true),
                actualstarttime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                actualendtime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                notes = table.Column<string>(type: "text", nullable: true),
                workshopplanningdate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_maintenancejob", x => x.id);
                table.ForeignKey(
                    name: "fk_maintenancejob_customer_customerid",
                    column: x => x.customerid,
                    principalTable: "customer",
                    principalColumn: "customerid");
                table.ForeignKey(
                    name: "fk_maintenancejob_vehicle_vehiclelicensenumber",
                    column: x => x.vehiclelicensenumber,
                    principalTable: "vehicle",
                    principalColumn: "licensenumber");
            });

        migrationBuilder.CreateIndex(
            name: "ix_maintenancejob_customerid",
            table: "maintenancejob",
            column: "customerid");

        migrationBuilder.CreateIndex(
            name: "ix_maintenancejob_vehiclelicensenumber",
            table: "maintenancejob",
            column: "vehiclelicensenumber");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "maintenancejob");

        migrationBuilder.DropTable(
            name: "customer");

        migrationBuilder.DropTable(
            name: "vehicle");
    }
}
