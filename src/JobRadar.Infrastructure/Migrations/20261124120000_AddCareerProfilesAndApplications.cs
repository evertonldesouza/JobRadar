using JobRadar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobRadar.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261124120000_AddCareerProfilesAndApplications")]
public partial class AddCareerProfilesAndApplications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApplicantProfiles",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Headline = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Skills = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                PreferredRoles = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                PreferredLocations = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                WorkMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                EmploymentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                MinimumSalary = table.Column<int>(type: "integer", nullable: true),
                SalaryCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApplicantProfiles", x => x.UserId);
                table.ForeignKey("FK_ApplicantProfiles_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "JobApplications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                JobId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_JobApplications", x => x.Id);
                table.ForeignKey("FK_JobApplications_Jobs_JobId", x => x.JobId, "Jobs", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_JobApplications_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex("IX_JobApplications_JobId", "JobApplications", "JobId");
        migrationBuilder.CreateIndex("IX_JobApplications_UserId_JobId", "JobApplications", new[] { "UserId", "JobId" }, unique: true);
        migrationBuilder.CreateIndex("IX_JobApplications_UserId_UpdatedAt", "JobApplications", new[] { "UserId", "UpdatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ApplicantProfiles");
        migrationBuilder.DropTable("JobApplications");
    }
}
