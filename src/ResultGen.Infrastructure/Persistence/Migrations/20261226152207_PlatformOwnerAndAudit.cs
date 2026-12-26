using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResultGen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOwnerAndAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChangedFields",
                table: "AuditLogs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SchoolInvites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolInvites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchoolInvites_Schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolInvites_SchoolId",
                table: "SchoolInvites",
                column: "SchoolId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolInvites_TokenHash",
                table: "SchoolInvites",
                column: "TokenHash",
                unique: true);

            // Until now this flag did nothing and only the demo seed set it, on an account with the shared demo password.
            // From here it lets someone create schools, so nobody keeps it: the owner comes from configuration at start-up. The old account is also locked for good.
            migrationBuilder.Sql("""UPDATE "AspNetUsers" SET "IsPlatformAdmin" = FALSE, "LockoutEnabled" = TRUE, "LockoutEnd" = '9999-12-31T00:00:00Z', "SecurityStamp" = upper(replace(gen_random_uuid()::text, '-', '')) WHERE "IsPlatformAdmin";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SchoolInvites");

            migrationBuilder.DropColumn(
                name: "ChangedFields",
                table: "AuditLogs");
        }
    }
}
