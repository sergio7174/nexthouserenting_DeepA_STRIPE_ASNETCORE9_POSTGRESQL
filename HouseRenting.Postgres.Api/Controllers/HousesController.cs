// Controllers/HousesController.cs

using System.Globalization;
using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/house")]
public class HousesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly string _uploadsRoot;

    public HousesController(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class DeleteImageRequest
    {
        public string? Image { get; set; }
    }

    public sealed class HouseFormRequest
    {
        public string? HouseCode { get; set; }
        public string? OwnerId { get; set; }
        public string? OwnerFullname { get; set; }
        public string? OwnerEmail { get; set; }
        public string? Description { get; set; }
        public string? Booked { get; set; }
        public string? Pincode { get; set; }
        public string? State { get; set; }
        public string? City { get; set; }
        public string? Street { get; set; }
        public string? Landmark { get; set; }
        public string? TotalRooms { get; set; }
        public string? LegalDocuments { get; set; }
        public string? RentPrice { get; set; }
        public string? Image { get; set; }
        public IFormFile? File { get; set; }
    }

    public sealed class UpdateHouseBookedRequest
    {
        public bool? Booked { get; set; }
    }

    private async Task<string> SaveUploadedFileAsync(IFormFile? file, string fallbackPath = "/uploads/default-house.jpg")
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

        var fileName = $"house-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

    private static bool ParseBool(string? raw, bool defaultValue = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        return raw.Trim().ToLowerInvariant() is "true" or "1" or "yes";
    }

    private static decimal ParseDecimal(string? raw, decimal defaultValue = 0m)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        return decimal.TryParse(
            raw.Trim(),
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : defaultValue;
    }

    private static object SerializeHouse(
        HouseEntity house,
        bool booked = false,
        string? description = null,
        string? pincode = null,
        string? landmark = null,
        string? totalRooms = null,
        string? legalDocuments = null)
    {
        return new Dictionary<string, object?>
        {
            ["_id"] = house.Id.ToString(),
            ["id"] = house.Id.ToString(),
            ["houseCode"] = house.HouseCode,
            ["ownerId"] = house.OwnerId.ToString(),
            ["ownerfullname"] = house.OwnerFullname,
            ["owneremail"] = house.OwnerEmail,
            ["description"] = description,
            ["booked"] = booked,
            ["pincode"] = pincode,
            ["state"] = house.State,
            ["city"] = house.City,
            ["street"] = house.Street,
            ["landmark"] = landmark,
            ["totalRooms"] = totalRooms,
            ["legalDocuments"] = legalDocuments,
            ["RentPrice"] = house.RentPrice,
            ["rent_price"] = house.RentPrice,
            ["image"] = house.Image,
            ["createdAt"] = house.CreatedAt.UtcDateTime
        };
    }

    private async Task<HashSet<Guid>> GetBookedHouseIdsAsync()
    {
        var houseIds = await _db.Bookings
            .Select(b => b.HouseId)
            .Distinct()
            .ToListAsync();

        return houseIds.ToHashSet();
    }

    private async Task<UserEntity?> ResolveOwnerAsync(string? ownerIdRaw, string? ownerEmailRaw)
    {
        if (!string.IsNullOrWhiteSpace(ownerIdRaw) && Guid.TryParse(ownerIdRaw.Trim(), out var ownerGuid))
        {
            var byId = await _db.Users.FirstOrDefaultAsync(u => u.Id == ownerGuid);
            if (byId is not null)
            {
                return byId;
            }
        }

        if (!string.IsNullOrWhiteSpace(ownerEmailRaw))
        {
            var normalizedEmail = ownerEmailRaw.Trim().ToLowerInvariant();
            return await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);
        }

        return null;
    }

    // POST /api/house/createhouse
    [HttpPost("createhouse")]
    public async Task<IActionResult> PostCreateHouse([FromForm] HouseFormRequest req, IFormFile? image)
    {
        try
        {
            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, "/uploads/default-house.jpg");
            Console.WriteLine($"Estoy en HouseController - PostCreateHouse - imagePath: {imagePath}");

            if (!string.IsNullOrWhiteSpace(req.HouseCode))
            {
                var normalizedCode = req.HouseCode.Trim();
                var exists = await _db.Houses.AnyAsync(h => h.HouseCode == normalizedCode);
                if (exists)
                {
                    return StatusCode(401, new { message = "houseCode already exits" });
                }
            }

            var ownerEntity = await ResolveOwnerAsync(req.OwnerId, req.OwnerEmail);
            var ownerId = ownerEntity?.Id
                          ?? (Guid.TryParse(req.OwnerId?.Trim(), out var parsedOwnerId) ? parsedOwnerId : Guid.Empty);

            if (ownerId == Guid.Empty)
            {
                return StatusCode(400, new { message = "Valid ownerId or existing owner email is required" });
            }

            var ownerFullname = !string.IsNullOrWhiteSpace(req.OwnerFullname)
                ? req.OwnerFullname.Trim()
                : ownerEntity?.Fullname ?? string.Empty;

            var ownerEmail = !string.IsNullOrWhiteSpace(req.OwnerEmail)
                ? req.OwnerEmail.Trim()
                : ownerEntity?.Email ?? string.Empty;

            var newHouse = new HouseEntity
            {
                Id = Guid.NewGuid(),
                HouseCode = req.HouseCode?.Trim() ?? string.Empty,
                OwnerId = ownerId,
                OwnerFullname = ownerFullname,
                OwnerEmail = ownerEmail,
                City = req.City?.Trim() ?? string.Empty,
                State = req.State?.Trim() ?? string.Empty,
                Street = req.Street?.Trim() ?? string.Empty,
                RentPrice = ParseDecimal(req.RentPrice, 0m),
                Image = imagePath,
                CreatedAt = DateTimeOffset.UtcNow
            };

            await _db.Houses.AddAsync(newHouse);
            await _db.SaveChangesAsync();

            var bookedFlag = ParseBool(req.Booked, false);
            return StatusCode(200, new
            {
                NewHouse = SerializeHouse(
                    newHouse,
                    booked: bookedFlag,
                    description: req.Description,
                    pincode: req.Pincode,
                    landmark: req.Landmark,
                    totalRooms: req.TotalRooms,
                    legalDocuments: req.LegalDocuments),
                message = "House Created Successfully .."
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"create house api issue : {ex.Message}", error = ex.Message });
        }
    }

    // POST /api/house/delete-image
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

    // GET /api/house/listAllHouses
    [HttpGet("listAllHouses")]
    public async Task<IActionResult> GetListAllHouses()
    {
        Console.WriteLine("Estoy en HouseController - GetListAllHouses");
        try
        {
            var houses = await _db.Houses
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            if (houses.Count > 0)
            {
                var bookedIds = await GetBookedHouseIdsAsync();
                return StatusCode(200, new
                {
                    success = true,
                    data = houses.Select(h => SerializeHouse(h, booked: bookedIds.Contains(h.Id))).ToList()
                });
            }

            return StatusCode(401, new { success = false });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/GetListAllHousesByOwnerId/{ownerId}
    [HttpGet("GetListAllHousesByOwnerId/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerId(string ownerId)
    {
        Console.WriteLine("Estoy en HouseController - GetListAllHousesByOwnerId");
        try
        {
            if (string.IsNullOrWhiteSpace(ownerId) || !Guid.TryParse(ownerId.Trim(), out var ownerGuid))
            {
                return StatusCode(400, new { message = "Valid ownerId is required to fetch houses by owner" });
            }

            var houses = await _db.Houses
                .Where(h => h.OwnerId == ownerGuid)
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            var bookedIds = await GetBookedHouseIdsAsync();
            var serialized = houses.Select(h => SerializeHouse(h, booked: bookedIds.Contains(h.Id))).ToList();

            return StatusCode(200, new
            {
                message = "All Houses fetched successfully for owner Id",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/listAllHousesBookedFalse
    [HttpGet("listAllHousesBookedFalse")]
    public async Task<IActionResult> GetListAllHousesBookedFalse()
    {
        Console.WriteLine("Estoy en HouseController - GetListAllHousesBookedFalse");
        try
        {
            var bookedIds = await GetBookedHouseIdsAsync();

            var houses = await _db.Houses
                .Where(h => !bookedIds.Contains(h.Id))
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            var serialized = houses.Select(h => SerializeHouse(h, booked: false)).ToList();
            return StatusCode(200, new
            {
                message = "All Bookings fetched successfully",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/listAllbyOwnerBfalse/{ownerId}
    [HttpGet("listAllbyOwnerBfalse/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerBfalse(string ownerId)
    {
        Console.WriteLine("Estoy en HouseController - GetListAllHousesByOwnerBfalse");
        try
        {
            if (string.IsNullOrWhiteSpace(ownerId) || !Guid.TryParse(ownerId.Trim(), out var ownerGuid))
            {
                return StatusCode(400, new { message = "Valid ownerId is required to fetch houses by owner" });
            }

            var bookedIds = await GetBookedHouseIdsAsync();

            var houses = await _db.Houses
                .Where(h => h.OwnerId == ownerGuid && !bookedIds.Contains(h.Id))
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            var serialized = houses.Select(h => SerializeHouse(h, booked: false)).ToList();
            return StatusCode(200, new
            {
                message = "All Houses fetched successfully for owner and booked: false",
                total = serialized.Count,
                availableHousesRaw = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/listAllbyOwnerBtrue/{ownerId}
    [HttpGet("listAllbyOwnerBtrue/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerBtrue(string ownerId)
    {
        try
        {
            Console.WriteLine("Estoy en HouseController - GetListAllHousesByOwnerBtrue");
            if (string.IsNullOrWhiteSpace(ownerId) || !Guid.TryParse(ownerId.Trim(), out var ownerGuid))
            {
                return StatusCode(400, new { message = "Valid ownerId is required to fetch houses by owner" });
            }

            var bookedIds = await GetBookedHouseIdsAsync();

            var houses = await _db.Houses
                .Where(h => h.OwnerId == ownerGuid && bookedIds.Contains(h.Id))
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            var serialized = houses.Select(h => SerializeHouse(h, booked: true)).ToList();
            return StatusCode(200, new
            {
                message = "Houses fetched successfully for owner and booked: true",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error fetching houses by owner: {ex}");
            return StatusCode(500, new { message = $"get houses by owner api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/get-single-House/{id}
    [HttpGet("get-single-House/{id}")]
    public async Task<IActionResult> GetSingleHouse(string id)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var houseGuid))
            {
                return StatusCode(400, new { message = "Invalid house id format" });
            }

            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (house is null)
            {
                return StatusCode(404, new { message = "House not found" });
            }

            var isBooked = await _db.Bookings.AnyAsync(b => b.HouseId == houseGuid);
            return StatusCode(200, new
            {
                message = "Single House Fetched Successfully",
                house = SerializeHouse(house, booked: isBooked)
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get single House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // DELETE /api/house/delete-house/{id}
    [HttpDelete("delete-house/{id}")]
    public async Task<IActionResult> DeleteHouse(string id)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var houseGuid))
            {
                return StatusCode(400, new { message = "Invalid house id format" });
            }

            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (house is not null)
            {
                _db.Houses.Remove(house);
                await _db.SaveChangesAsync();
            }

            return StatusCode(200, new { message = "House Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"delete House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-house/{id}
    [HttpPut("update-house/{id}")]
    public async Task<IActionResult> PutUpdateHouse(string id, [FromForm] HouseFormRequest req, IFormFile? image)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var houseGuid))
            {
                return StatusCode(400, new { message = "Invalid house id format" });
            }

            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (house is null)
            {
                return StatusCode(401, new { message = "House Not updated successfully" });
            }

            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, req.Image ?? house.Image ?? "/uploads/default-house.jpg");

            if (!string.IsNullOrWhiteSpace(req.HouseCode))
            {
                house.HouseCode = req.HouseCode.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerId) && Guid.TryParse(req.OwnerId.Trim(), out var newOwnerId))
            {
                house.OwnerId = newOwnerId;
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerFullname))
            {
                house.OwnerFullname = req.OwnerFullname.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerEmail))
            {
                house.OwnerEmail = req.OwnerEmail.Trim();
            }

            if (req.City is not null)
            {
                house.City = req.City.Trim();
            }

            if (req.State is not null)
            {
                house.State = req.State.Trim();
            }

            if (req.Street is not null)
            {
                house.Street = req.Street.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.RentPrice))
            {
                house.RentPrice = ParseDecimal(req.RentPrice, house.RentPrice);
            }

            house.Image = imagePath;

            await _db.SaveChangesAsync();

            var isBooked = ParseBool(req.Booked, await _db.Bookings.AnyAsync(b => b.HouseId == houseGuid));
            return StatusCode(200, new
            {
                message = "House updated successfully",
                updatedHouse = SerializeHouse(
                    house,
                    booked: isBooked,
                    description: req.Description,
                    pincode: req.Pincode,
                    landmark: req.Landmark,
                    totalRooms: req.TotalRooms,
                    legalDocuments: req.LegalDocuments)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-housebooked/{id}
    [HttpPut("update-housebooked/{id}")]
    public async Task<IActionResult> PutUpdateHouseBooked(string id, [FromBody] UpdateHouseBookedRequest req)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(id) || !Guid.TryParse(id.Trim(), out var houseGuid))
            {
                return StatusCode(400, new { message = "House id is required" });
            }

            if (req.Booked is null)
            {
                return StatusCode(400, new { message = "Booked status is required" });
            }

            Console.WriteLine($"Estoy en HouseController - PutUpdateHouseBooked - id: {id}");
            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (house is null)
            {
                return StatusCode(404, new { message = "House not found" });
            }

            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "House updated successfully",
                updatedHousebooked = SerializeHouse(house, booked: req.Booked.Value)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House booked api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-houseOLdImage/{id}
    [HttpPut("update-houseOLdImage/{id}")]
    public async Task<IActionResult> PutUpdateHouseOldImage(string id, [FromBody] HouseFormRequest req)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(id) || !Guid.TryParse(id.Trim(), out var houseGuid))
            {
                return StatusCode(400, new { message = "House id is required" });
            }

            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (house is null)
            {
                return StatusCode(404, new { message = "House not found" });
            }

            if (!string.IsNullOrWhiteSpace(req.HouseCode))
            {
                house.HouseCode = req.HouseCode.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerId) && Guid.TryParse(req.OwnerId.Trim(), out var newOwnerId))
            {
                house.OwnerId = newOwnerId;
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerFullname))
            {
                house.OwnerFullname = req.OwnerFullname.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.OwnerEmail))
            {
                house.OwnerEmail = req.OwnerEmail.Trim();
            }

            if (req.City is not null)
            {
                house.City = req.City.Trim();
            }

            if (req.State is not null)
            {
                house.State = req.State.Trim();
            }

            if (req.Street is not null)
            {
                house.Street = req.Street.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.RentPrice))
            {
                house.RentPrice = ParseDecimal(req.RentPrice, house.RentPrice);
            }

            if (req.Image is not null)
            {
                house.Image = req.Image;
            }

            await _db.SaveChangesAsync();

            var bookedFlag = ParseBool(req.Booked, await _db.Bookings.AnyAsync(b => b.HouseId == houseGuid));
            var serialized = SerializeHouse(
                house,
                booked: bookedFlag,
                description: req.Description,
                pincode: req.Pincode,
                landmark: req.Landmark,
                totalRooms: req.TotalRooms,
                legalDocuments: req.LegalDocuments);

            return StatusCode(200, new
            {
                message = "House updated successfully",
                updatedHouse = serialized
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House api issue: {ex.Message}", error = ex.Message });
        }
    }
}