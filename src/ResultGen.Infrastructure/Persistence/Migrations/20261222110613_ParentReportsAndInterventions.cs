using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResultGen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParentReportsAndInterventions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentReportId",
                table: "AIExecutions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Interventions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    TermId = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SourceRecommendationId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Interventions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Interventions_AIRecommendations_SourceRecommendationId",
                        column: x => x.SourceRecommendationId,
                        principalTable: "AIRecommendations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Interventions_SchoolClasses_SchoolClassId",
                        column: x => x.SchoolClassId,
                        principalTable: "SchoolClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Interventions_Schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Interventions_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Interventions_Terms_TermId",
                        column: x => x.TermId,
                        principalTable: "Terms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Interventions_Topics_TopicId",
                        column: x => x.TopicId,
                        principalTable: "Topics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ParentReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    TermId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromptVersion = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FallbackFromModel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OutputJson = table.Column<string>(type: "jsonb", nullable: false),
                    EditedJson = table.Column<string>(type: "jsonb", nullable: true),
                    EvidenceJson = table.Column<string>(type: "jsonb", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParentReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParentReports_SchoolClasses_SchoolClassId",
                        column: x => x.SchoolClassId,
                        principalTable: "SchoolClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParentReports_Schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParentReports_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParentReports_Terms_TermId",
                        column: x => x.TermId,
                        principalTable: "Terms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterventionStudents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SchoolId = table.Column<Guid>(type: "uuid", nullable: false),
                    InterventionId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    BaselinePercent = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    BaselineAssessmentCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterventionStudents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InterventionStudents_Interventions_InterventionId",
                        column: x => x.InterventionId,
                        principalTable: "Interventions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InterventionStudents_Schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InterventionStudents_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AIExecutions_ParentReportId",
                table: "AIExecutions",
                column: "ParentReportId");

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_SchoolClassId",
                table: "Interventions",
                column: "SchoolClassId");

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_SchoolId_Status_StartDate",
                table: "Interventions",
                columns: new[] { "SchoolId", "Status", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_SourceRecommendationId",
                table: "Interventions",
                column: "SourceRecommendationId");

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_SubjectId",
                table: "Interventions",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_TermId_SchoolClassId_SubjectId",
                table: "Interventions",
                columns: new[] { "TermId", "SchoolClassId", "SubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_Interventions_TopicId",
                table: "Interventions",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_InterventionStudents_InterventionId_StudentId",
                table: "InterventionStudents",
                columns: new[] { "InterventionId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InterventionStudents_SchoolId",
                table: "InterventionStudents",
                column: "SchoolId");

            migrationBuilder.CreateIndex(
                name: "IX_InterventionStudents_StudentId",
                table: "InterventionStudents",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentReports_SchoolClassId",
                table: "ParentReports",
                column: "SchoolClassId");

            migrationBuilder.CreateIndex(
                name: "IX_ParentReports_SchoolId_Status_CreatedAt",
                table: "ParentReports",
                columns: new[] { "SchoolId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ParentReports_StudentId_TermId",
                table: "ParentReports",
                columns: new[] { "StudentId", "TermId" });

            migrationBuilder.CreateIndex(
                name: "IX_ParentReports_TermId",
                table: "ParentReports",
                column: "TermId");

            migrationBuilder.AddForeignKey(
                name: "FK_AIExecutions_ParentReports_ParentReportId",
                table: "AIExecutions",
                column: "ParentReportId",
                principalTable: "ParentReports",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AIExecutions_ParentReports_ParentReportId",
                table: "AIExecutions");

            migrationBuilder.DropTable(
                name: "InterventionStudents");

            migrationBuilder.DropTable(
                name: "ParentReports");

            migrationBuilder.DropTable(
                name: "Interventions");

            migrationBuilder.DropIndex(
                name: "IX_AIExecutions_ParentReportId",
                table: "AIExecutions");

            migrationBuilder.DropColumn(
                name: "ParentReportId",
                table: "AIExecutions");
        }
    }
}
