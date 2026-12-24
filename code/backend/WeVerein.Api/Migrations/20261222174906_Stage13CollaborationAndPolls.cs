using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeVerein.Api.Migrations;

/// <inheritdoc />
public partial class _20261222174906_Stage13CollaborationAndPolls : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "VideoMeetingUrl",
            table: "Meetings",
            type: "TEXT",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ChatRooms",
            columns: table => new
            {
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                RoomType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                PostingPolicy = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                ReactionPolicy = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                IsPublic = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatRooms", x => x.ChatRoomId);
                table.UniqueConstraint("AK_ChatRooms_OrganizationId_ChatRoomId", x => new { x.OrganizationId, x.ChatRoomId });
                table.ForeignKey(
                    name: "FK_ChatRooms_Groups_OrganizationId_GroupId",
                    columns: x => new { x.OrganizationId, x.GroupId },
                    principalTable: "Groups",
                    principalColumns: new[] { "OrganizationId", "GroupId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ChatRooms_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ForumThreads",
            columns: table => new
            {
                ForumThreadId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                TargetGroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ForumThreads", x => x.ForumThreadId);
                table.UniqueConstraint("AK_ForumThreads_OrganizationId_ForumThreadId", x => new { x.OrganizationId, x.ForumThreadId });
                table.ForeignKey(
                    name: "FK_ForumThreads_Members_OrganizationId_CreatedBy",
                    columns: x => new { x.OrganizationId, x.CreatedBy },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ForumThreads_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Polls",
            columns: table => new
            {
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                SelectionMode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                Visibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                TargetGroupIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                OpensAt = table.Column<long>(type: "INTEGER", nullable: false),
                ClosesAt = table.Column<long>(type: "INTEGER", nullable: false),
                ResultVisibility = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                IsAnonymous = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Polls", x => x.PollId);
                table.UniqueConstraint("AK_Polls_OrganizationId_PollId", x => new { x.OrganizationId, x.PollId });
                table.ForeignKey(
                    name: "FK_Polls_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ChatMemberships",
            columns: table => new
            {
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                MemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                JoinedAt = table.Column<long>(type: "INTEGER", nullable: false),
                Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatMemberships", x => new { x.OrganizationId, x.ChatRoomId, x.MemberId });
                table.ForeignKey(
                    name: "FK_ChatMemberships_ChatRooms_OrganizationId_ChatRoomId",
                    columns: x => new { x.OrganizationId, x.ChatRoomId },
                    principalTable: "ChatRooms",
                    principalColumns: new[] { "OrganizationId", "ChatRoomId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ChatMemberships_Members_OrganizationId_MemberId",
                    columns: x => new { x.OrganizationId, x.MemberId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ChatMessages",
            columns: table => new
            {
                ChatMessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ChatRoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                SenderId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                SentAt = table.Column<long>(type: "INTEGER", nullable: false),
                AttachmentIds = table.Column<string>(type: "TEXT", nullable: false, defaultValueSql: "'[]'"),
                ReportStatus = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false, defaultValue: "None"),
                ReportedByMemberId = table.Column<Guid>(type: "TEXT", nullable: true),
                ReportedAt = table.Column<long>(type: "INTEGER", nullable: true),
                ReportReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                HiddenAt = table.Column<long>(type: "INTEGER", nullable: true),
                HiddenBy = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChatMessages", x => x.ChatMessageId);
                table.ForeignKey(
                    name: "FK_ChatMessages_ChatRooms_OrganizationId_ChatRoomId",
                    columns: x => new { x.OrganizationId, x.ChatRoomId },
                    principalTable: "ChatRooms",
                    principalColumns: new[] { "OrganizationId", "ChatRoomId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ChatMessages_Members_OrganizationId_SenderId",
                    columns: x => new { x.OrganizationId, x.SenderId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ChatMessages_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ForumPosts",
            columns: table => new
            {
                ForumPostId = table.Column<Guid>(type: "TEXT", nullable: false),
                OrganizationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ForumThreadId = table.Column<Guid>(type: "TEXT", nullable: false),
                AuthorId = table.Column<Guid>(type: "TEXT", nullable: false),
                Body = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ForumPosts", x => x.ForumPostId);
                table.ForeignKey(
                    name: "FK_ForumPosts_ForumThreads_OrganizationId_ForumThreadId",
                    columns: x => new { x.OrganizationId, x.ForumThreadId },
                    principalTable: "ForumThreads",
                    principalColumns: new[] { "OrganizationId", "ForumThreadId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ForumPosts_Members_OrganizationId_AuthorId",
                    columns: x => new { x.OrganizationId, x.AuthorId },
                    principalTable: "Members",
                    principalColumns: new[] { "OrganizationId", "MemberId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ForumPosts_Organizations_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organizations",
                    principalColumn: "OrganizationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PollOptions",
            columns: table => new
            {
                PollOptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PollOptions", x => x.PollOptionId);
                table.ForeignKey(
                    name: "FK_PollOptions_Polls_PollId",
                    column: x => x.PollId,
                    principalTable: "Polls",
                    principalColumn: "PollId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PollVotes",
            columns: table => new
            {
                PollVoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollId = table.Column<Guid>(type: "TEXT", nullable: false),
                PollOptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                VoterMemberId = table.Column<Guid>(type: "TEXT", nullable: false),
                SubmittedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PollVotes", x => x.PollVoteId);
                table.ForeignKey(
                    name: "FK_PollVotes_PollOptions_PollOptionId",
                    column: x => x.PollOptionId,
                    principalTable: "PollOptions",
                    principalColumn: "PollOptionId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PollVotes_Polls_PollId",
                    column: x => x.PollId,
                    principalTable: "Polls",
                    principalColumn: "PollId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMemberships_OrganizationId_MemberId",
            table: "ChatMemberships",
            columns: new[] { "OrganizationId", "MemberId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_OrganizationId_ChatRoomId_SentAt",
            table: "ChatMessages",
            columns: new[] { "OrganizationId", "ChatRoomId", "SentAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatMessages_OrganizationId_SenderId",
            table: "ChatMessages",
            columns: new[] { "OrganizationId", "SenderId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatRooms_OrganizationId_GroupId",
            table: "ChatRooms",
            columns: new[] { "OrganizationId", "GroupId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChatRooms_OrganizationId_RoomType",
            table: "ChatRooms",
            columns: new[] { "OrganizationId", "RoomType" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumPosts_OrganizationId_AuthorId",
            table: "ForumPosts",
            columns: new[] { "OrganizationId", "AuthorId" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumPosts_OrganizationId_ForumThreadId_CreatedAt",
            table: "ForumPosts",
            columns: new[] { "OrganizationId", "ForumThreadId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumThreads_OrganizationId_CreatedAt",
            table: "ForumThreads",
            columns: new[] { "OrganizationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ForumThreads_OrganizationId_CreatedBy",
            table: "ForumThreads",
            columns: new[] { "OrganizationId", "CreatedBy" });

        migrationBuilder.CreateIndex(
            name: "IX_PollOptions_PollId_SortOrder",
            table: "PollOptions",
            columns: new[] { "PollId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_Polls_OrganizationId_ClosesAt",
            table: "Polls",
            columns: new[] { "OrganizationId", "ClosesAt" });

        migrationBuilder.CreateIndex(
            name: "IX_PollVotes_PollId_VoterMemberId_PollOptionId",
            table: "PollVotes",
            columns: new[] { "PollId", "VoterMemberId", "PollOptionId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PollVotes_PollOptionId",
            table: "PollVotes",
            column: "PollOptionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChatMemberships");

        migrationBuilder.DropTable(
            name: "ChatMessages");

        migrationBuilder.DropTable(
            name: "ForumPosts");

        migrationBuilder.DropTable(
            name: "PollVotes");

        migrationBuilder.DropTable(
            name: "ChatRooms");

        migrationBuilder.DropTable(
            name: "ForumThreads");

        migrationBuilder.DropTable(
            name: "PollOptions");

        migrationBuilder.DropTable(
            name: "Polls");

        migrationBuilder.DropColumn(
            name: "VideoMeetingUrl",
            table: "Meetings");
    }
}
