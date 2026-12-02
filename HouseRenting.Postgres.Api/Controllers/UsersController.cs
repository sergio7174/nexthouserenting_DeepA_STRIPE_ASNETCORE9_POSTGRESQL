// Controllers/UsersController.cs

using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/user")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly string _uploadsRoot;

    public UsersController(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class DeleteImageRequest
    {
        public string? Image { get; set; }
    }

    public sealed class UserFormRequest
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

    public sealed class UpdatePasswordRequest
    {
        public string? Password { get; set; }
    }

    private async Task<string?> SaveUploadedFileAsync(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return null;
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

    private static object SerializeUser(
        UserEntity user,
        string? image = "/uploads/default-user.jpg",
        string? ide = null,
        string? phoneNumber = null)
    {
        return new Dictionary<string, object?>
        {
            ["_id"] = user.Id.ToString(),
            ["id"] = user.Id.ToString(),
            ["fullName"] = user.Fullname,
            ["fullname"] = user.Fullname,
            ["email"] = user.Email,
            ["ide"] = ide,
            ["phone"] = user.Phone,
            ["role"] = user.Role,
            ["image"] = user.Image ?? "/uploads/default-user.jpg",
            ["createdAt"] = user.CreatedAt.UtcDateTime,
            ["updatedAt"] = user.CreatedAt.UtcDateTime
        };
    }

    // POST /api/user/delete-image
    [HttpPost("delete-image")]
    public IActionResult PostDeleteImage([FromBody] DeleteImageRequest req)
    {
        var filePath = req.Image;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Ok(new { message = "File not found" });
        }

        try
        {
            var resolvedPath = Path.IsPathRooted(filePath)
                ? filePath
                : Path.Combine(Directory.GetCurrentDirectory(), filePath.TrimStart('/', '\\'));

            if (!System.IO.File.Exists(resolvedPath))
            {
                return Ok(new { message = "File not found" });
            }

            System.IO.File.Delete(resolvedPath);
            return Ok(new { message = "File deleted successfully" });
        }
        catch (Exception ex)
        {
            return Ok(new { message = "Error deleting file", error = ex.Message });
        }
    }

    // GET /api/user/getallusers
    [HttpGet("getallusers")]
    public async Task<IActionResult> GetAllUsers()
    {
        Console.WriteLine("UsersController - GetAllUsers");
        try
        {
            var allUsers = await _db.Users
                .OrderByDescending(u => u.CreatedAt)
                .Take(12)
                .ToListAsync();

            Console.WriteLine($"UsersController - GetAllUsers - count: {allUsers.Count}");
            return StatusCode(200, new
            {
                success = true,
                data = allUsers.Select(u => SerializeUser(u)).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching users data",
                error = ex.Message
            });
        }
    }

    // GET /api/user/uemailcheck/{uemail}
    [HttpGet("uemailcheck/{uemail}")]
    public async Task<IActionResult> GetUserEmailCheck(string uemail)
    {
        Console.WriteLine(uemail);
        try
        {
            var normalized = uemail.Trim().ToLowerInvariant();
            var matches = await _db.Users
                .Where(u => u.Email.ToLower() == normalized)
                .ToListAsync();

            return Ok(matches.Select(u => SerializeUser(u)).ToList());
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // GET /api/user/getuserbyid/{userid}
    [HttpGet("getuserbyid/{userid}")]
    public async Task<IActionResult> GetUserById(string userid)
    {
        Console.WriteLine(userid);
        try
        {
            if (!Guid.TryParse(userid.Trim(), out var userGuid))
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
            Console.WriteLine($"UsersController - GetUserById - found: {user is not null}");
            if (user is null)
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            return Ok(SerializeUser(user));
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // PUT /api/user/updateuser/{userid}
    [HttpPut("updateuser/{userid}")]
    public async Task<IActionResult> GetUserByIdAndUpdate(string userid, [FromBody] UserFormRequest req)
    {
        try
        {
            if (!Guid.TryParse(userid.Trim(), out var userGuid))
            {
                return StatusCode(400, "No record with given Id ");
            }

            Console.WriteLine($"UsersController - UpdateUser - id: {userid}, fullName: {req.FullName}");

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
            if (user is null)
            {
                Console.WriteLine("User not found");
                return StatusCode(401, new { message = "Booking Not updated successfully" });
            }

            if (!string.IsNullOrWhiteSpace(req.FullName))
            {
                user.Fullname = req.FullName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.Email))
            {
                user.Email = req.Email.Trim().ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(req.Password))
            {
                user.PasswordHash = req.Password.StartsWith("$2a$") || req.Password.StartsWith("$2b$") || req.Password.StartsWith("$2y$")
                    ? req.Password
                    : BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
            }

            if (!string.IsNullOrWhiteSpace(req.Role))
            {
                user.Role = req.Role.Trim();
            }

            await _db.SaveChangesAsync();

            var serialized = SerializeUser(user, req.Image ?? "/uploads/default-user.jpg", req.Ide, req.PhoneNumber);
            return StatusCode(200, new { message = "Booking updated successfully", data = serialized });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in Update User : {ex}");
            return StatusCode(500, new { message = $"Error in Update User : {ex.Message}" });
        }
    }

    // PUT /api/user/updateuserNewImage/{userid}
    [HttpPut("updateuserNewImage/{userid}")]
    public async Task<IActionResult> GetUserByIdAndUpdateNewImage(string userid, [FromForm] UserFormRequest req, IFormFile? image)
    {
        try
        {
            Console.WriteLine($"UsersController - UpdateUserNewImage - id: {userid}");
            if (!Guid.TryParse(userid.Trim(), out var userGuid))
            {
                return StatusCode(400, "No record with given Id ");
            }

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
            if (user is null)
            {
                return StatusCode(401, new { message = "User Not updated successfully" });
            }

            var uploaded = image ?? req.File;
            var savedPath = await SaveUploadedFileAsync(uploaded) ?? req.Image ?? "/uploads/default-user.jpg";

            if (!string.IsNullOrWhiteSpace(req.FullName))
            {
                user.Fullname = req.FullName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.Email))
            {
                user.Email = req.Email.Trim().ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(req.Password))
            {
                user.PasswordHash = req.Password.StartsWith("$2a$") || req.Password.StartsWith("$2b$") || req.Password.StartsWith("$2y$")
                    ? req.Password
                    : BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
            }

            if (!string.IsNullOrWhiteSpace(req.Role))
            {
                user.Role = req.Role.Trim();
            }

            await _db.SaveChangesAsync();

            var serialized = SerializeUser(user, savedPath, req.Ide, req.PhoneNumber);
            return StatusCode(200, new { message = "User updated successfully", data = serialized });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in Update User : {ex}");
            return StatusCode(500, new { message = $"Error in Update User : {ex.Message}" });
        }
    }

    // GET /api/user/profile/{userid}
    [HttpGet("profile/{userid}")]
    public async Task<IActionResult> GetProfileData(string userid)
    {
        try
        {
            if (!Guid.TryParse(userid.Trim(), out var userGuid))
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
            if (user is null)
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            return Ok(SerializeUser(user));
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // PUT /api/user/updatepassword/{id}
    [HttpPut("updatepassword/{id}")]
    public async Task<IActionResult> PutUpdatePassword(string id, [FromBody] UpdatePasswordRequest req)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(req.Password) || !Guid.TryParse(id.Trim(), out var userGuid))
            {
                return StatusCode(401, new { message = "Password Not updated successfully" });
            }

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
            if (user is null)
            {
                Console.WriteLine("User not found");
                return StatusCode(401, new { message = "Password Not updated successfully" });
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "Password updated successfully",
                updatedUserPassword = SerializeUser(user)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating password: {ex}");
            return StatusCode(500, new { message = $"Error updating password: {ex.Message}" });
        }
    }

    // DELETE /api/user/delete-user/{id}
    [HttpDelete("delete-user/{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        try
        {
            if (Guid.TryParse(id.Trim(), out var userGuid))
            {
                var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid);
                if (user is not null)
                {
                    _db.Users.Remove(user);
                    await _db.SaveChangesAsync();
                }
            }

            return StatusCode(200, new { message = "House Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"delete House api issue : {ex.Message}", error = ex.Message });
        }
    }
}