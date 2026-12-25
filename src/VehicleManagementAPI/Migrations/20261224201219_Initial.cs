using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pitstop.VehicleManagementAPI.Migrations;

/// <inheritdoc />
public partial class _20261224201219_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "outboxmessage",
            columns: table => new
            {
                sequence = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                messageid = table.Column<Guid>(type: "uuid", nullable: false),
                messagetype = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                data = table.Column<string>(type: "text", nullable: false),
                createdat = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outboxmessage", x => x.sequence);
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "outboxmessage");

        migrationBuilder.DropTable(
            name: "vehicle");
    }
}
