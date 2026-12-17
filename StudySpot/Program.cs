using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StudySpot.Commands;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using static StudySpot.Common.LoginLimitConstants;
using static StudySpot.Common.ValidationConstants;

var createsAdministrator = CreateAdminCommand.IsRequested(args);

// Rejected before anything else starts. The arguments are not repeated, because one of them may be a password.
if (createsAdministrator && args is not [CreateAdminCommand.Name])
{
    Console.Error.WriteLine(CreateAdminCommand.Usage);
    return CreateAdminCommand.CannotRun;
}

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<StudySpotDbContext>(options =>
    options.UseSqlServer(connectionString, sqlOptions =>
        // SQL Server 2019 (the LocalDB version used for development) supports level 150.
        sqlOptions.UseCompatibilityLevel(150)));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = PasswordMinLength;
        options.Password.RequireNonAlphanumeric = false;

        options.User.RequireUniqueEmail = true;
        // The email is also the user name, so the other characters allowed in an email address are added.
        options.User.AllowedUserNameCharacters += "!#$%&'*/=?^`{|}~";
        options.SignIn.RequireConfirmedAccount = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

        // Version 2 limits the key columns, so they fit in SQL Server indexes.
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
    })
    .AddEntityFrameworkStores<StudySpotDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Every address has its own limit, and only the actions marked with the policy are counted.
    options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = RequestsPerWindow,
            Window = TimeSpan.FromSeconds(WindowSeconds)
        }));

    options.OnRejected = (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    };
});

// The clock of the computer. The tests replace it to fix the current week.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LoginConcurrencyLimiter>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
builder.Services.AddScoped<IAdministratorProvisioningService, AdministratorProvisioningService>();
builder.Services.AddScoped<IFavoriteService, FavoriteService>();
builder.Services.AddScoped<IPlaceTypeService, PlaceTypeService>();
builder.Services.AddScoped<IReviewModerationService, ReviewModerationService>();
builder.Services.AddScoped<IReviewReportService, ReviewReportService>();
builder.Services.AddScoped<IReviewService, ReviewService>();
builder.Services.AddScoped<IStudyGoalService, StudyGoalService>();
builder.Services.AddScoped<IStudyPlaceService, StudyPlaceService>();
builder.Services.AddScoped<IStudySessionService, StudySessionService>();
builder.Services.AddScoped<IStudyStatisticsService, StudyStatisticsService>();

builder.Services.AddControllersWithViews();

if (createsAdministrator)
{
    // The command writes its own messages. Without log providers nothing else reaches the console.
    builder.Logging.ClearProviders();
}

var app = builder.Build();

if (createsAdministrator)
{
    return await CreateAdminCommand.RunAsync(app.Services, app.Environment, new ConsoleTerminal());
}

await app.Services.SeedRolesAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Status");

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// Before the default route, so an address that starts with the name of an area reaches the area.
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

return 0;
