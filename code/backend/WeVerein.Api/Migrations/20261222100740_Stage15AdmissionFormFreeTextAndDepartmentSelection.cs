using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222100740_Stage15AdmissionFormFreeTextAndDepartmentSelection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ShowInAdmissionForm",
            table: "Groups",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "FreeText",
            table: "AdmissionForms",
            type: "TEXT",
            maxLength: 4000,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ShowInAdmissionForm",
            table: "Groups");

        migrationBuilder.DropColumn(
            name: "FreeText",
            table: "AdmissionForms");
    }
}
