using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResultGen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PasswordLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "SchoolInvites",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolInvites_UserId",
                table: "SchoolInvites",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_SchoolInvites_AspNetUsers_UserId",
                table: "SchoolInvites",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SchoolInvites_AspNetUsers_UserId",
                table: "SchoolInvites");

            migrationBuilder.DropIndex(
                name: "IX_SchoolInvites_UserId",
                table: "SchoolInvites");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "SchoolInvites");
        }
    }
}
