using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddJobTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_task",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    JobId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    AssigneeUserId = table.Column<int>(type: "integer", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PriorityId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    DoneByUserId = table.Column<int>(type: "integer", nullable: true),
                    DoneDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_task", x => x.Id);
                    table.CheckConstraint("CK_job_task_Done", "(\"DoneByUserId\" IS NOT NULL) = (\"StatusId\" = 3) AND (\"DoneDate\" IS NOT NULL) = (\"StatusId\" = 3)");
                    table.CheckConstraint("CK_job_task_Ids", "\"TypeId\" BETWEEN 1 AND 5 AND \"PriorityId\" BETWEEN 1 AND 3 AND \"StatusId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_job_task_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_task_job_JobId",
                        column: x => x.JobId,
                        principalTable: "job",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_task_user_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_task_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_task_user_DoneByUserId",
                        column: x => x.DoneByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_task_AssigneeUserId",
                table: "job_task",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_task_CompanyId_Number",
                table: "job_task",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_task_CompanyId_StatusId_DueDate",
                table: "job_task",
                columns: new[] { "CompanyId", "StatusId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_job_task_CreatedByUserId",
                table: "job_task",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_task_DoneByUserId",
                table: "job_task",
                column: "DoneByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_task_JobId",
                table: "job_task",
                column: "JobId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
