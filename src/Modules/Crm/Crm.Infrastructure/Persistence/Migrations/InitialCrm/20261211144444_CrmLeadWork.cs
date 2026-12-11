using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Crm.Infrastructure.Persistence.Migrations.InitialCrm;

/// <summary>
/// CRM-R1: the lead's lost reason, next follow-up, the project it became and an unfinished conversion's
/// progress, plus <c>crm_lead_activities</c> (the lead's history). <c>ActorEmployeeId</c> gets the same
/// raw-SQL cross-schema FK to <c>hr.employees</c> as the module's other "who did this" columns
/// (docs/cross-schema-foreign-keys.md); EF does not know about it.
/// </summary>
public partial class CrmLeadWork : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ConversionClientId",
            schema: "crm",
            table: "crm_leads",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ConversionProjectId",
            schema: "crm",
            table: "crm_leads",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "ConversionScopeConfirmed",
            schema: "crm",
            table: "crm_leads",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "ConversionSiteId",
            schema: "crm",
            table: "crm_leads",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ConvertedProjectId",
            schema: "crm",
            table: "crm_leads",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LostReason",
            schema: "crm",
            table: "crm_leads",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "NextFollowUpAtUtc",
            schema: "crm",
            table: "crm_leads",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "crm_lead_activities",
            schema: "crm",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                LeadId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<int>(type: "integer", nullable: false),
                Body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                FromStatus = table.Column<int>(type: "integer", nullable: true),
                ToStatus = table.Column<int>(type: "integer", nullable: true),
                FollowUpAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ActorEmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_crm_lead_activities", x => x.Id);
                table.ForeignKey(
                    name: "FK_crm_lead_activities_crm_leads_LeadId",
                    column: x => x.LeadId,
                    principalSchema: "crm",
                    principalTable: "crm_leads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_crm_leads_NextFollowUpAtUtc",
            schema: "crm",
            table: "crm_leads",
            column: "NextFollowUpAtUtc",
            filter: "\"NextFollowUpAtUtc\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_crm_lead_activities_LeadId_CreatedAtUtc",
            schema: "crm",
            table: "crm_lead_activities",
            columns: new[] { "LeadId", "CreatedAtUtc" });

        migrationBuilder.Sql("""
            ALTER TABLE crm.crm_lead_activities ADD CONSTRAINT fk_crm_lead_activities_actor
            FOREIGN KEY ("ActorEmployeeId") REFERENCES hr.employees("Id") ON DELETE RESTRICT;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE crm.crm_lead_activities DROP CONSTRAINT IF EXISTS fk_crm_lead_activities_actor;");

        migrationBuilder.DropTable(
            name: "crm_lead_activities",
            schema: "crm");

        migrationBuilder.DropIndex(
            name: "IX_crm_leads_NextFollowUpAtUtc",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "ConversionClientId",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "ConversionProjectId",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "ConversionScopeConfirmed",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "ConversionSiteId",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "ConvertedProjectId",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "LostReason",
            schema: "crm",
            table: "crm_leads");

        migrationBuilder.DropColumn(
            name: "NextFollowUpAtUtc",
            schema: "crm",
            table: "crm_leads");
    }
}
