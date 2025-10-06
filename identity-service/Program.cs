using Azure;
using Azure.Core;
using identity_service;
using identity_service.Dto.Request;
using identity_service.Dto.Response;
using identity_service.Exceptions;
using identity_service.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using JwtRegisteredClaimNames = Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames;

var builder = WebApplication.CreateBuilder(args);

// config sql server
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<Context>(options => options.UseSqlServer(connectionString));

// session 
builder.Services.AddDistributedMemoryCache();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(120);
    options.Cookie.HttpOnly = false;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.None;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always; 
});

// configuring authentication (jwt)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // custom read token from cookie
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Get token from cookie "access_token"
                if (context.Request.Cookies.ContainsKey("access_token"))
                {
                    context.Token = context.Request.Cookies["access_token"];
                }

                return Task.CompletedTask;
            } 
        };

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"] ?? throw new ArgumentNullException()))
        };
    });
builder.Services.AddAuthorization();

// Register ProblemDetails service
builder.Services.AddProblemDetails();
// add exception hanlder
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<Context>();
    context.Database.EnsureCreated(); // create if not exists
}

app.UseSession();

// authentication and authorization
app.UseAuthentication();
app.UseAuthorization();

// handle exception
app.UseExceptionHandler();
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;

    if (response.StatusCode == StatusCodes.Status404NotFound)
    {
        var problem = new ProblemDetails
        {
            Status = 404,
            Title = "Resource Not Found",
            Type = "https://xhuong.com/docs/error",
            Detail = "The requested URL was not found on this server.",
            Instance = context.HttpContext.Request.Path
        };

        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        problem.Extensions["timestamp"] = DateTime.Now;

        response.ContentType = "application/json";
        await response.WriteAsJsonAsync(problem);
    }
});

app.MapGet("/", () => "Hello World!");

app.MapGet("/users", async (Context db) =>
{
    var users = await db.Users.ToListAsync();
    return new ApiResponse
    {
        Result = users
    };
}).RequireAuthorization();

app.MapGet("/users/my-profile", async (HttpContext context, Context db, ILogger<Program> logger) =>
{
    // get sub claim
    var username = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    logger.LogInformation("Username {username}", username);

    var user = await db.Users.FirstOrDefaultAsync(x => x.Username == username)
        ?? throw new AppException(ErrorCode.USER_NOT_FOUND.WithMessage("Invalid username"));

    var response = new UserResponse
    {
        FullName = user.FullName,
        Username = user.Username,
        UserId = user.UserId
    };

    return Results.Ok(new ApiResponse
    {
        Result = response
    });

}).RequireAuthorization();

app.MapPost("/auth/register", async (RegisterRequest request, Context db) =>
{

    var user = new User
    {
        Username = request.Username,
        Password = request.Password,
        FullName = request.FullName
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok();

});

app.MapPost("/auth/login", async (LoginRequest request, HttpContext context, Context db) =>
{

    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == request.Username)
        ?? throw new AppException(ErrorCode.USER_NOT_FOUND.WithMessage("Invalid username"));
    if (user.Password == request.Password)
    {
        var signKey = builder.Configuration["Jwt:Key"] ?? throw new ArgumentNullException();
        
        // generate token
        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signKey));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        // add claims
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Username)
        };


        var expireMinutes = 120d; // default value
        double.TryParse(builder.Configuration["Jwt:Expire"], out expireMinutes);

        var jwtSecurityToken = new JwtSecurityToken(
            builder.Configuration["Jwt:Issuer"],
            builder.Configuration["Jwt:Audience"],
            claims,
            null,
            DateTime.Now.AddMinutes(expireMinutes),
            credentials
        );

        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwtSecurityToken);
        var response = new AuthenticateResponse
        {
            User = new UserResponse
            {
                UserId = user.UserId,
                FullName = user.FullName,
                Username = user.Username
            },
            // sign token
            Token = accessToken,
        };

        // save token in cookie
        context.Response.Cookies.Append("access_token", accessToken, new CookieOptions
        {
            HttpOnly = false,
            Secure = true,         
            SameSite = SameSiteMode.None,
            Expires = DateTimeOffset.UtcNow.AddMinutes(expireMinutes)
        });


        return Results.Ok(new ApiResponse
        {
            Result = response,
        });
    }
    else
        throw new AppException(ErrorCode.USER_NOT_FOUND.WithMessage("Password incorrect"));

});

app.MapGet("/exception", () =>
{
    throw new InvalidOperationException("Sample Exception");
});
//app.MapGet("/users/{id:int}", (int id)
//    => id <= 0 ? Results.BadRequest() : Results.Ok("Find user success"));

app.MapGet("/users/{id:int}", (int id)
    => id <= 0 ? throw new AppException(ErrorCode.USER_NOT_FOUND.WithMessage("Invalid user id")) : Results.Ok("Find user success"));

app.Run();
