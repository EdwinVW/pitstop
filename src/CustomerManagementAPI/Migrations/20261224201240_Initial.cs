using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pitstop.CustomerManagementAPI.Migrations;

/// <inheritdoc />
public partial class _20261224201240_Initial : Migration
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
                address = table.Column<string>(type: "text", nullable: true),
                postalcode = table.Column<string>(type: "text", nullable: true),
                city = table.Column<string>(type: "text", nullable: true),
                telephonenumber = table.Column<string>(type: "text", nullable: true),
                emailaddress = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customer", x => x.customerid);
            });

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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "customer");

        migrationBuilder.DropTable(
            name: "outboxmessage");
    }
}
