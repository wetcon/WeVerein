using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Hosting.WindowsServices;

if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
{
    Directory.SetCurrentDirectory(AppContext.BaseDirectory);
}
var builder = WebApplication.CreateBuilder(args);
DeploymentConfigurationLoader.LoadExternalConfiguration(builder.Configuration, builder.Configuration);
DeploymentConfigurationValidator.ValidateDeploymentSettings(builder.Configuration);
var tlsStoreCertificate = DeploymentConfigurationValidator.ValidateNetwork(builder.Configuration, builder.Environment);
builder.Host.UseWindowsService(options => options.ServiceName = "WeVerein");
var configuredBackupSettings = builder.Configuration.GetSection("Backup").Get<BackupSettings>() ?? new BackupSettings();
DeploymentConfigurationValidator.ValidateBackupSettings(configuredBackupSettings);
var trustForwardedHeaders = builder.Configuration.GetValue("Deployment:TrustForwardedHeaders", false);
var redirectHttpToHttps = builder.Configuration.GetValue("Deployment:RedirectHttpToHttps", false);
var httpsRedirectPort = DeploymentConfigurationValidator.GetHttpsPort(builder.Configuration);
var maxRequestBodySize = DeploymentConfigurationValidator.ComputeMaxRequestBodySize(
    builder.Configuration.GetValue<long?>("FileStorage:MaxFileSizeBytes"));

var enableTestEndpoints = builder.Configuration.GetValue("EnableTestEndpoints", false);
var databaseConnectionString = builder.Configuration.GetConnectionString("Database");
if (enableTestEndpoints)
{
    if (!builder.Environment.IsEnvironment("Testing") || !UiTestDatabaseGuard.IsAllowed(databaseConnectionString))
    {
        throw new InvalidOperationException("Test endpoints require the Testing environment and the dedicated SQLite UI test database.");
    }
}
builder.Services.AddDbContext<WeVereinDbContext>(options => options.UseSqlite(databaseConnectionString));
DeploymentServices.ConfigureDataProtection(builder.Services, builder.Configuration);
if (redirectHttpToHttps)
{
    builder.Services.AddHttpsRedirection(options =>
    {
        if (httpsRedirectPort is { } port) options.HttpsPort = port;
    });
}
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = maxRequestBodySize;
    options.AddServerHeader = false;
    if (tlsStoreCertificate is not null)
        options.ConfigureHttpsDefaults(https => https.ServerCertificate = tlsStoreCertificate);
});

builder.Services
    .AddIdentity<Administrator, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<WeVereinDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication().AddCookie("MemberPortal", options =>
{
    options.Cookie.Name = "DeinVerein.Member";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async context =>
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<WeVereinDbContext>();
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var stamp = context.Principal?.FindFirstValue("member_stamp");
        if (!Guid.TryParse(id, out var accountId) || !Guid.TryParse(stamp, out var securityStamp) ||
            !await db.MemberAccounts.AsNoTracking().AnyAsync(account => account.MemberAccountId == accountId &&
                account.SecurityStamp == securityStamp && !account.IsBlocked && account.VerifiedAt != null &&
                db.Members.Any(member => member.OrganizationId == account.OrganizationId &&
                    member.MemberId == account.MemberId && !member.IsDeleted), context.HttpContext.RequestAborted))
            context.RejectPrincipal();
    };
});

builder.Services.AddScoped<IUserClaimsPrincipalFactory<Administrator>, AdministratorClaimsPrincipalFactory>();
builder.Services.AddScoped<IAuditEntryService, AuditEntryService>();
builder.Services.AddScoped<IMeetingService, MeetingService>();
builder.Services.AddScoped<IEventService, EventService>();
builder.Services.AddScoped<IPollService, PollService>();
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<IForumService, ForumService>();
builder.Services.AddScoped<IContactService, ContactService>();
builder.Services.AddScoped<IFinanceService, FinanceService>();
builder.Services.AddScoped<IFeePlanService, FeePlanService>();
builder.Services.AddScoped<IContributionService, ContributionService>();
builder.Services.AddScoped<IDfbNetPreviewService, DfbNetPreviewService>();
builder.Services.AddScoped<IDfbNetImportService, DfbNetImportService>();
builder.Services.AddScoped<IDfbNetDraftService, DfbNetDraftService>();
builder.Services.AddScoped<IDfbNetPaymentDetailsService, DfbNetPaymentDetailsService>();
builder.Services.AddScoped<IContributionRunService, ContributionRunService>();
builder.Services.AddScoped<IMemberXmlExportService>(services =>
    new MemberXmlExportService(services.GetRequiredService<WeVereinDbContext>()));
builder.Services.AddScoped<IBlsvExportService, BlsvExportService>();
builder.Services.AddScoped<IBlsvDivisionAssignmentService, BlsvDivisionAssignmentService>();
builder.Services.AddScoped<IMemberStatisticService, MemberStatisticService>();
builder.Services.AddSingleton<ISmtpSettingsProtector, DataProtectionSmtpSettingsProtector>();
builder.Services.AddScoped<ISmtpSettingsService, SmtpSettingsService>();
builder.Services.AddScoped<IEmailTemplateService, EmailTemplateService>();
builder.Services.AddScoped<INotificationEmailService, NotificationEmailService>();
builder.Services.AddScoped<IEmailCampaignService, EmailCampaignService>();
builder.Services.AddScoped<IAutomatedEmailService, AutomatedEmailService>();
if (enableTestEndpoints)
{
    builder.Services.AddSingleton<UiTestInvitationSender>();
    builder.Services.AddSingleton<IMemberInvitationSender>(services => services.GetRequiredService<UiTestInvitationSender>());
    builder.Services.AddSingleton<IContributionPreNotificationSender, UiTestContributionPreNotificationSender>();
    builder.Services.AddSingleton<UiTestEmailSender>();
    builder.Services.AddScoped<IEmailSender>(services => services.GetRequiredService<UiTestEmailSender>());
}
else
{
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
    builder.Services.AddScoped<IMemberInvitationSender, SmtpMemberInvitationSender>();
    builder.Services.AddScoped<IContributionPreNotificationSender, SmtpContributionPreNotificationSender>();
}
builder.Services.AddHostedService<EmailDispatchBackgroundService>();
builder.Services.Configure<BackupSettings>(builder.Configuration.GetSection("Backup"));
builder.Services.AddSingleton<IBackupFileSystem, BackupFileSystem>();
builder.Services.AddScoped<IBackupService, BackupService>();
builder.Services.AddHostedService<BackupBackgroundService>();
builder.Services.AddScoped<IMemberAccessService, MemberAccessService>();
builder.Services.AddScoped<IMemberInvitationBatchService, MemberInvitationBatchService>();
builder.Services.AddHostedService<MemberInvitationBackgroundService>();
builder.Services.AddSingleton<IPasswordResetMailQueue, PasswordResetMailQueue>();
builder.Services.AddScoped<PasswordResetMailSender>();
builder.Services.AddHostedService<PasswordResetMailWorker>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddScoped<AdministrationInvitationMailer>();
builder.Services.AddScoped<IMemberPortalService, MemberPortalService>();
builder.Services.AddScoped<MemberRequestRetentionService>();
builder.Services.AddHostedService<MemberRequestRetentionBackgroundService>();
builder.Services.AddScoped<MembershipCardService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PushTransport>();
builder.Services.AddSingleton<IWebPushSettingsProtector, DataProtectionWebPushSettingsProtector>();
builder.Services.AddScoped<IWebPushSettingsService, WebPushSettingsService>();
builder.Services.AddHostedService<PushWorker>();
builder.Services.AddScoped<IAdmissionService, AdmissionService>();
builder.Services.AddScoped<ICourseService, CourseService>();
builder.Services.AddScoped<ICoursePaymentService, CoursePaymentService>();
builder.Services.AddHostedService<CourseBackgroundService>();
builder.Services.AddScoped<IEventInvitationService, EventInvitationService>();
builder.Services.AddScoped<IEmailLogService, EmailLogService>();
builder.Services.AddScoped<ITaskService, TaskService>();
builder.Services.AddSingleton<IFileContentStore>(_ => new FileContentStore(
    FileContentStore.ResolveRoot(builder.Configuration, databaseConnectionString)));
builder.Services.AddScoped<IFileService>(services => new FileService(
    services.GetRequiredService<WeVereinDbContext>(),
    services.GetRequiredService<IFileContentStore>(),
    builder.Configuration.GetValue<long?>("FileStorage:MaxFileSizeBytes") ?? FileService.DefaultMaximumFileSizeBytes));
builder.Services.AddScoped<IMemberFileService, MemberFileService>();
builder.Services.AddScoped<AdministrationService>();
builder.Services.AddScoped<RecycleBinService>();
builder.Services.AddScoped<DataQualityService>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddScoped<IAuthorizationHandler, AnyPermissionAuthorizationHandler>();
builder.Services.AddScoped<IAuthorizationHandler, ActiveAdministratorHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("MemberPortal", policy => policy.AddAuthenticationSchemes("MemberPortal").RequireAuthenticatedUser());
    options.AddPolicy("AuthenticatedSession", policy => policy.RequireAuthenticatedUser());
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .AddRequirements(new ActiveAdministratorRequirement())
        .Build();
    options.AddPolicy("MembersRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("members.read")));
    options.AddPolicy("MembersWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("members.write")));
    options.AddPolicy("AuditRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("audit.read")));
    options.AddPolicy("MeetingsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("meetings.read")));
    options.AddPolicy("MeetingsWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("meetings.write")));
    options.AddPolicy("LocationsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new AnyPermissionRequirement("meetings.read", "courses.read", "administration.read")));
    options.AddPolicy("LocationsWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new AnyPermissionRequirement("meetings.write", "administration.write")));
    options.AddPolicy("ContactsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("contacts.read")));
    options.AddPolicy("ContactsWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("contacts.write")));
    options.AddPolicy("CommunicationsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("communications.read")));
    options.AddPolicy("CommunicationsWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("communications.write")));
    options.AddPolicy("FinanceRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("finance.read")));
    options.AddPolicy("FinanceReadOrWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new AnyPermissionRequirement("finance.read", "finance.write")));
    options.AddPolicy("FinanceWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("finance.write")));
    options.AddPolicy("AdministrationRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("administration.read")));
    options.AddPolicy("AdministrationWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("administration.write")));
    options.AddPolicy("RolesManage", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("roles.manage")));
    options.AddPolicy("NotificationsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("notifications.read")));
    options.AddPolicy("TasksRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("tasks.read")));
    options.AddPolicy("TasksWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("tasks.write")));
    options.AddPolicy("ChatRoomsRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new AnyPermissionRequirement("tasks.read", "members.write")));
    options.AddPolicy("FilesRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("files.read")));
    options.AddPolicy("FilesWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("files.write")));
    options.AddPolicy("CoursesRead", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("courses.read")));
    options.AddPolicy("CoursesWrite", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement("courses.write")));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var memberLoginPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1000 : 20;
    options.AddPolicy("MemberLogin", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = memberLoginPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    var adminLoginPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1000 : 20;
    options.AddPolicy("AdminLogin", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = adminLoginPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    var publicFormsPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1000 : 5;
    options.AddPolicy("PublicForms", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = publicFormsPermitLimit, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
    var membershipCardPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1000 : 60;
    options.AddPolicy("MembershipCard", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = membershipCardPermitLimit, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
    var passwordResetPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1000 : 10;
    options.AddPolicy("PasswordReset", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = passwordResetPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "DeinVerein.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = async context =>
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<WeVereinDbContext>();
        var options = context.HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Identity.IdentityOptions>>().Value;
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var organizationId = context.Principal?.FindFirstValue("organization_id");
        var stamp = context.Principal?.FindFirstValue(options.ClaimsIdentity.SecurityStampClaimType);
        if (!Guid.TryParse(id, out var administratorId) || !Guid.TryParse(organizationId, out var parsedOrganizationId) ||
            string.IsNullOrEmpty(stamp) ||
            !await db.Users.AsNoTracking().AnyAsync(user => user.Id == administratorId &&
                user.OrganizationId == parsedOrganizationId && user.SecurityStamp == stamp,
                context.HttpContext.RequestAborted))
            context.RejectPrincipal();
    };
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();
if (trustForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto |
                                   ForwardedHeaders.XForwardedHost;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Database")))
{
    throw new InvalidOperationException("ConnectionStrings:Database must be configured.");
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var applyMigrations = builder.Configuration.GetValue(
    "Database:ApplyMigrationsOnStartup",
    app.Environment.IsDevelopment());
if (enableTestEndpoints && !applyMigrations)
{
    throw new InvalidOperationException("The SQLite UI test database requires application migrations.");
}
var bootstrapOrganizationName = builder.Configuration["Bootstrap:OrganizationName"];
var bootstrapAdministratorEmail = builder.Configuration["Bootstrap:AdministratorEmail"];
var bootstrapAdministratorPassword = builder.Configuration["Bootstrap:AdministratorPassword"];
var bootstrapWebPushGenerateKeyPair = builder.Configuration.GetValue("Bootstrap:WebPushGenerateKeyPair", false);
var bootstrapWebPushSubject = (builder.Configuration["Bootstrap:WebPushSubject"] ?? "").Trim();
var bootstrapValues = new[]
{
    bootstrapOrganizationName,
    bootstrapAdministratorEmail,
    bootstrapAdministratorPassword
};
var hasBootstrapValue = bootstrapValues.Any(value => !string.IsNullOrWhiteSpace(value));

if (hasBootstrapValue && bootstrapValues.Any(string.IsNullOrWhiteSpace))
{
    throw new InvalidOperationException(
        "Bootstrap:OrganizationName, Bootstrap:AdministratorEmail and Bootstrap:AdministratorPassword must be configured together.");
}

if (hasBootstrapValue && !applyMigrations)
{
    throw new InvalidOperationException(
        "Database:ApplyMigrationsOnStartup must be enabled when bootstrapping the first administrator.");
}

if (bootstrapWebPushGenerateKeyPair)
{
    if (!WebPushSettingsService.IsValidSubject(bootstrapWebPushSubject))
        throw new InvalidOperationException(
            "Bootstrap:WebPushSubject muss eine absolute https:- oder mailto:-Adresse mit höchstens 500 Zeichen sein.");
    if (!applyMigrations)
        throw new InvalidOperationException(
            "Database:ApplyMigrationsOnStartup must be enabled when generating initial Web Push settings.");
}

if (applyMigrations)
{
    var sqliteConnection = new SqliteConnectionStringBuilder(databaseConnectionString);
    if (sqliteConnection.Mode == SqliteOpenMode.ReadWriteCreate &&
        !string.IsNullOrWhiteSpace(sqliteConnection.DataSource) &&
        sqliteConnection.DataSource != ":memory:")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sqliteConnection.DataSource))!);
    }
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
    if (enableTestEndpoints)
    {
        await UiTestDatabaseGuard.PrepareAsync(databaseConnectionString!, CancellationToken.None);
    }
    if (enableTestEndpoints && !await UiTestDatabaseGuard.IsMarkedAsync(dbContext, CancellationToken.None))
    {
        throw new InvalidOperationException("The SQLite UI test database marker is missing.");
    }
    await dbContext.Database.MigrateAsync();

    var isEmptyDatabase = !await dbContext.Organizations.AnyAsync() && !await dbContext.Users.AnyAsync();
    var useDefaultBootstrap = !hasBootstrapValue && isEmptyDatabase;
    if (useDefaultBootstrap && !DeploymentConfigurationValidator.AllowsDevelopmentDefaultBootstrap(app.Environment, enableTestEndpoints))
    {
        throw new InvalidOperationException(
            "Die Datenbank ist leer und es sind keine Bootstrap-Angaben gesetzt. Bitte Bootstrap:OrganizationName, " +
            "Bootstrap:AdministratorEmail und Bootstrap:AdministratorPassword konfigurieren.");
    }
    if (useDefaultBootstrap)
    {
        bootstrapOrganizationName = "MeinVerein";
        bootstrapAdministratorEmail = "admin@meinverein";
        bootstrapAdministratorPassword = "admin";
        app.Logger.LogWarning(
            "Die Datenbank ist leer und es sind keine Bootstrap-Angaben gesetzt. Es werden die Standardwerte verwendet: " +
            "Organisation MeinVerein, Administrator admin@meinverein.");
    }

    if (useDefaultBootstrap || hasBootstrapValue)
    {
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Administrator>>();
        if (!await userManager.Users.AnyAsync())
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            var organization = new Organization
            {
                OrganizationId = Guid.NewGuid(),
                Name = bootstrapOrganizationName!,
                CreatedAt = DateTimeOffset.UtcNow
            };
            dbContext.Organizations.Add(organization);
            await dbContext.SaveChangesAsync();
            await MainGroupService.GetOrCreateAsync(dbContext, organization.OrganizationId, CancellationToken.None);
            await dbContext.SaveChangesAsync();

            var administrator = new Administrator
            {
                Id = Guid.NewGuid(),
                UserName = bootstrapAdministratorEmail,
                Email = bootstrapAdministratorEmail,
                EmailConfirmed = true,
                OrganizationId = organization.OrganizationId
            };
            if (useDefaultBootstrap)
            {
                administrator.NormalizedUserName = userManager.NormalizeName(bootstrapAdministratorEmail);
                administrator.NormalizedEmail = userManager.NormalizeEmail(bootstrapAdministratorEmail);
                administrator.PasswordHash = userManager.PasswordHasher.HashPassword(administrator, bootstrapAdministratorPassword!);
                administrator.SecurityStamp = Guid.NewGuid().ToString();
                administrator.ConcurrencyStamp = Guid.NewGuid().ToString();
                dbContext.Users.Add(administrator);
                await dbContext.SaveChangesAsync();
            }
            else
            {
                var createResult = await userManager.CreateAsync(administrator, bootstrapAdministratorPassword!);
                if (!createResult.Succeeded)
                {
                    var errors = string.Join("; ", createResult.Errors.Select(error => error.Description));
                    throw new InvalidOperationException($"Could not create the bootstrap administrator: {errors}");
                }
            }

            var administratorRole = new OrganizationRole
            {
                RoleId = Guid.NewGuid(),
                OrganizationId = organization.OrganizationId,
                Name = "Administrator",
                Permissions = JsonSerializer.Serialize(AdministrationService.SupportedPermissions),
                IsSystemRole = true
            };
            dbContext.OrganizationRoles.Add(administratorRole);
            dbContext.AdministratorRoleAssignments.Add(new AdministratorRoleAssignment
            {
                OrganizationId = organization.OrganizationId,
                AdministratorId = administrator.Id,
                RoleId = administratorRole.RoleId
            });
            await dbContext.SaveChangesAsync();
            if (bootstrapWebPushGenerateKeyPair &&
                !await dbContext.OrganizationWebPushSettings.AnyAsync(
                    item => item.OrganizationId == organization.OrganizationId, CancellationToken.None))
            {
                var (publicKey, privateKey) = WebPushKeyPairGenerator.Generate();
                var protector = scope.ServiceProvider.GetRequiredService<IWebPushSettingsProtector>();
                dbContext.OrganizationWebPushSettings.Add(new OrganizationWebPushSettings
                {
                    OrganizationId = organization.OrganizationId,
                    PublicKey = publicKey,
                    EncryptedPrivateKey = protector.Protect(privateKey),
                    Subject = bootstrapWebPushSubject,
                    UpdatedAt = DateTimeOffset.UtcNow,
                    UpdatedBy = administrator.Id
                });
                await dbContext.SaveChangesAsync();
            }
            await transaction.CommitAsync();
            app.Logger.LogInformation(
                useDefaultBootstrap
                    ? "Created default administrator for organization {OrganizationId}."
                    : "Created initial administrator for organization {OrganizationId}.",
                organization.OrganizationId);
        }
    }
}
// WAL erlaubt parallele Lesezugriffe während Schreibvorgängen und verhindert still zurückgerollte Updates bei gleichzeitigen Listenaktualisierungen.
await using (var sqliteScope = app.Services.CreateAsyncScope())
{
    var sqliteDbContext = sqliteScope.ServiceProvider.GetRequiredService<WeVereinDbContext>();
    if (sqliteDbContext.Database.IsSqlite())
    {
        await sqliteDbContext.Database.OpenConnectionAsync();
        try
        {
            await using var journalCommand = sqliteDbContext.Database.GetDbConnection().CreateCommand();
            journalCommand.CommandText = "PRAGMA journal_mode=WAL;";
            await journalCommand.ExecuteScalarAsync();
        }
        finally
        {
            await sqliteDbContext.Database.CloseConnectionAsync();
        }
    }
}
if (trustForwardedHeaders) app.UseForwardedHeaders();
if (redirectHttpToHttps) app.UseHttpsRedirection();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<StaticFileCacheMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
