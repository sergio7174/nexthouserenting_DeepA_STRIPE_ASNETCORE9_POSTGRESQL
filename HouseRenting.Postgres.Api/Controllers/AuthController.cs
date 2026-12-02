// Controllers/AuthController.cs

using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly string _uploadsRoot;

    public AuthController(AppDbContext db, IConfiguration config, IWebHostEnvironment env)
    {
        _db = db;
        _config = config;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class SignUpFormRequest
    {
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Password { get; set; }
        public string? Ide { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Role { get; set; }
        public string? Image { get; set; }
        public IFormFile? File { get; set; }
    }

    public sealed class LoginRequest
    {
        public string? Email { get; set; }
        public string? Password { get; set; }
    }

    private async Task<string> SaveUploadedFileAsync(IFormFile? file, string fallbackPath = "/uploads/default-user.jpg")
    {
        if (file is null || file.Length == 0)
        {
            return fallbackPath;
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".jpg";
        }

        var fileName = $"user-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

    private static object SerializeUser(UserEntity user, string? imagePath = null, string? ide = null, string? phoneNumber = null)
    {
        return new
        {
            id = user.Id.ToString(),
            _id = user.Id.ToString(),
            fullname = user.Fullname,
            email = user.Email,
            ide,
            phoneNumber,
            role = user.Role,
            phone = user.Phone,
            image = user.Image ?? "/uploads/default-user.jpg",
            createdAt = user.CreatedAt.UtcDateTime,
            updatedAt = user.CreatedAt.UtcDateTime
        };
    }

    private string GenerateJwtToken(UserEntity user)
    {
        var secret = _config["Jwt:Secret"]
                     ?? throw new InvalidOperationException("JWT signing secret is not configured.");

        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
            System.Text.Encoding.UTF8.GetBytes(secret));
        var creds = new Microsoft.IdentityModel.Tokens.SigningCredentials(
            key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256);

        var claims = new[]
{
    new System.Security.Claims.Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, user.Id.ToString()),
    new System.Security.Claims.Claim("id", user.Id.ToString()),
    new System.Security.Claims.Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Email, user.Email),
    new System.Security.Claims.Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Name, user.Fullname),
    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, user.Role)
};

        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddDays(7),
            signingCredentials: creds);

        return new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token);
    }

    // POST /api/auth/signUp
    [HttpPost("signUp")]
    public async Task<IActionResult> SignUp([FromForm] SignUpFormRequest req, IFormFile? image)
    {
        try
        {
            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, req.Image ?? "/uploads/default-user.jpg");
            Console.WriteLine($"Estoy en AuthController - signUp - line 120 - imagePath: {imagePath}");
            Console.WriteLine($"Estoy en AuthController - signUp - line 121 -fullName={req.FullName}, email={req.Email}, role={req.Role}");
            Console.WriteLine($"Estoy en AuthController - signUp - line 122 -phone={req.PhoneNumber}");
          

            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
            {
                return StatusCode(200, new { message = "Email and password not present" });
            }

            var normalizedEmail = req.Email.Trim().ToLowerInvariant();
            var emailExists = await _db.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

            if (emailExists is not null)
            {
                Console.WriteLine($"Estoy en AuthController - signUp - emailExists: {emailExists.Email}");
                return StatusCode(200, new { message = "Email already exits" });
            }

            var hashedPassword = BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
            var resolvedRole = string.IsNullOrWhiteSpace(req.Role) ? "tenant" : req.Role.Trim();
            var resolvedFullname = string.IsNullOrWhiteSpace(req.FullName) ? normalizedEmail : req.FullName.Trim();
            var resolvedPhone = req.PhoneNumber?.Trim() ?? string.Empty;

            var newUser = new UserEntity
            {
                Id = Guid.NewGuid(),
                Fullname = resolvedFullname,
                Email = normalizedEmail,
                PasswordHash = hashedPassword,
                Role = resolvedRole,
                Phone = resolvedPhone,
                Image = imagePath,
                CreatedAt = DateTimeOffset.UtcNow
            };

            await _db.Users.AddAsync(newUser);
            await _db.SaveChangesAsync();

            var serializedUser = SerializeUser(newUser, imagePath, req.Ide, req.PhoneNumber);
            return StatusCode(200, new
            {
                newUser = serializedUser,
                message = "User Register Successfully .."
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new
            {
                success = false,
                message = $"Register api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }

    // POST /api/auth/login
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        try
        {
            Console.WriteLine($"Estoy en AuthController - line 179 - login - email: {req.Email}");

            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
            {
                return StatusCode(200, new { message = "User does not exists" });
            }

            var normalizedEmail = req.Email.Trim().ToLowerInvariant();
            var user = await _db.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);
            
            Console.WriteLine($"Estoy en AuthController - line 190 - login - user.Image: {user?.Image}");

            if (user is null)
            {
                Console.WriteLine("Estoy en AuthController - login - not user");
                return StatusCode(200, new { message = "User does not exists" });
            }

            var storedPassword = user.PasswordHash;
            bool isMatchedPassword = false;

            if (!string.IsNullOrEmpty(storedPassword))
            {
                if (storedPassword.StartsWith("$2a$") || storedPassword.StartsWith("$2b$") || storedPassword.StartsWith("$2y$"))
                {
                    isMatchedPassword = BCrypt.Net.BCrypt.Verify(req.Password, storedPassword);
                }
                else
                {
                    isMatchedPassword = storedPassword == req.Password;
                }
            }

            if (!isMatchedPassword)
            {
                Console.WriteLine("Estoy en AuthController - login - Invalid Credentials");
                return StatusCode(200, new { message = "Invalid Credentials!, Incorrect Password .." });
            }

            var token = GenerateJwtToken(user);

            return StatusCode(200, new
            {
                user = SerializeUser(user),
                token,
                message = "Login Successful"
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new
            {
                success = false,
                message = $"Login api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }

    // GET /api/auth/getoneadmin
    [HttpGet("getoneadmin")]
    public async Task<IActionResult> GetOneAdmin()
    {
        Console.WriteLine("Estoy en AuthController - getOneAdmin");
        try
        {
            var numberOfAdmins = await _db.Users
                .CountAsync(u => u.Role.ToLower() == "admin");

            if (numberOfAdmins > 0)
            {
                Console.WriteLine($"Estoy en AuthController - getOneAdmin - found: {numberOfAdmins}");
                return StatusCode(200, new { data = numberOfAdmins });
            }

            const string haveAdminFalse = "false";
            Console.WriteLine($"Register api issue, IsAdmin not found .. !, maybe Not Data in Database. haveAdmin:{numberOfAdmins}");
            return StatusCode(200, new
            {
                message = "Register api issue, Admin not found .. !, maybe Not Data in Database.",
                haveAdmin = haveAdminFalse
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new
            {
                message = $"Register api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }
}