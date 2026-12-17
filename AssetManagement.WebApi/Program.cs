using System.Text;
using Asp.Versioning;
using AssetManagement.Database.data;
using AssetManagement.Models.db;
using AssetManagement.Repositories.IRepos;
using AssetManagement.Repositories.IRepos.IDbChecker;
using AssetManagement.Repositories.IRepos.IDbInitializer;
using AssetManagement.Repositories.Repos;
using AssetManagement.Repositories.Repos.DbChecker;
using AssetManagement.Repositories.Repos.DbInitializer;
using AssetManagement.WebApi.Middleware;
using AssetManagement.WebApi.OpenApi;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddAuthorization();

// DbContext
builder.Services.AddDbContext<AssetManagementDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("LocalDatabase")
    )
);


//builder.Services.AddDbContext<AssetManagementDbContext>
//    (options => options.UseSqlServer(builder.Configuration.GetConnectionString("LocalDatabase")));
builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<AssetManagementDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddApiVersioning(options =>
{
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.ReportApiVersions = true;
})
.AddMvc()
.AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
})
.AddOpenApi(options =>
{
    options.Document.AddDocumentTransformer((document, context, _) =>
    {
        document.Info = new OpenApiInfo
        {
            Version = context.DocumentName,
            Title = $"AssetManagement {context.DocumentName}",
            Description = "Api to manage asset",
            TermsOfService = new Uri("https://logicninja.com/terms"),
            Contact = new OpenApiContact
            {
                Name = "Logic Ninja",
                Url = new Uri("https://logicninja.com")
            },
            License = new OpenApiLicense
            {
                Name = "License",
                Url = new Uri("https://logicninja.com/license")
            }
        };
        return Task.CompletedTask;
    });
    options.Document.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});


builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IDbChecker, DbChecker>();
builder.Services.AddScoped<IDbInitializer, DbInitializer>();


// Add services to the container.
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowSpecificOrigins", policy =>
    {
        policy.WithOrigins(
                "https://localhost:7195",
                "https://localhost:5233",
                "http://localhost:5173",
                "http://localhost:3001",
                "http://tanvirul-001-site1.mtempurl.com/",
                "http://localhost:39166/"
            ) // Add allowed origins
            .AllowAnyHeader() // Allow specific headers or use .WithHeaders()
            .AllowAnyMethod() // Allow specific methods or use .WithMethods()
            .AllowCredentials();
    });

});

var key = builder.Configuration.GetValue<string>("TokenSetting:SecretKey") ?? "";

builder.Services.AddAuthentication(x =>
{
    x.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    x.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(x =>
{
    x.RequireHttpsMetadata = false;
    x.SaveToken = true;
    x.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ValidateIssuer = false,
        ValidateAudience = false,

    };
});

var app = builder.Build();

app.UseExceptionHandler();

// Configure the HTTP request pipeline.
app.MapOpenApi().WithDocumentPerVersion();
app.MapScalarApiReference(options =>
{
    options.WithTitle("AssetManagement API")
           .AddPreferredSecuritySchemes(JwtBearerDefaults.AuthenticationScheme);

    var descriptions = app.DescribeApiVersions();
    for (var i = 0; i < descriptions.Count; i++)
    {
        var description = descriptions[i];
        var isDefault = i == descriptions.Count - 1;
        options.AddDocument(
            documentName: description.GroupName,
            title: $"AssetManagement {description.GroupName}",
            isDefault: isDefault);
    }
});

// Redirect root URL to Scalar UI
app.MapGet("/", context =>
{
    context.Response.Redirect("/scalar");
    return Task.CompletedTask;
});

// Enable serving static files from wwwroot
app.UseStaticFiles();

//app.MapIdentityApi<ApplicationUser>();

app.UseCors("AllowSpecificOrigins");
app.MapHealthChecks("/health");
app.UseAuthentication();
app.UseAuthorization();
app.UseHttpsRedirection();
app.MapControllers();

var conStr = builder.Configuration.GetConnectionString("LocalDatabase") ?? "";
if (!await ChecksDbConnection(app, conStr))
{
    // stop app completely
    return;
}
await SeedDatabaseAsync(app);

app.Run();


static async Task<bool> ChecksDbConnection(WebApplication app, string connectionString)
{
    using var scope = app.Services.CreateScope();
    var dbChecker = scope.ServiceProvider.GetRequiredService<IDbChecker>();
    bool isConnected = await dbChecker.IsDbConnectedAsync(connectionString);
    if (!isConnected)
    {
        app.Logger.LogCritical("Database connection failed. Application is shutting down.");
        return false;
    }

    app.Logger.LogInformation("Database is connected.");
    return true;
}
static async Task SeedDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var dbInitializer = scope.ServiceProvider.GetRequiredService<IDbInitializer>();
    await dbInitializer.InitializeAsync();
}