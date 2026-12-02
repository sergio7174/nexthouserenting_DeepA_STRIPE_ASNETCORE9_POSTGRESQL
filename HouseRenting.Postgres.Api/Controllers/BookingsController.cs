// Controllers/BookingsController.cs

using System.Globalization;
using System.Text.Json;
using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/booking")]
public class BookingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly string _uploadsRoot;

    public BookingsController(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class CreateBookingRequest
    {
        public string? OwnerId { get; set; }
        public string? OwnerFullname { get; set; }
        public string? OwnerEmail { get; set; }
        public string? TenantId { get; set; }
        public string? TenantFullname { get; set; }
        public string? TenantEmail { get; set; }
        public string? HouseId { get; set; }
        public string? HouseCode { get; set; }
        public string? State { get; set; }
        public string? City { get; set; }
        public string? Street { get; set; }
        public string? Image { get; set; }
        public object? RentPrice { get; set; }
    }

    public sealed class BookingFormRequest
    {
        public string? NamePlan { get; set; }
        public string? Description { get; set; }
        public string? TrialDays { get; set; }
        public string? Features { get; set; }
        public string? TimeDays { get; set; }
        public string? Cost { get; set; }
        public string? Code { get; set; }
        public string? Status { get; set; }
        public object? RentPrice { get; set; }
        public object? OwnerChecked { get; set; }
        public string? ApprovalStatus { get; set; }
        public string? MaintenaceRequest { get; set; }
        public string? MaintenaceRequestStatus { get; set; }
        public IFormFile? File { get; set; }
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

        var fileName = $"booking-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

    private static decimal ParseMonthlyPrice(object? rawPrice)
    {
        if (rawPrice is null)
        {
            return 0m;
        }

        if (rawPrice is JsonElement elem)
        {
            if (elem.ValueKind == JsonValueKind.Number && elem.TryGetDecimal(out var num))
            {
                return num;
            }
            if (elem.ValueKind == JsonValueKind.String &&
                decimal.TryParse(elem.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedStr))
            {
                return parsedStr;
            }
            return 0m;
        }

        if (rawPrice is decimal dec) return dec;
        if (rawPrice is double d) return (decimal)d;
        if (rawPrice is int i) return i;
        if (rawPrice is long l) return l;

        return decimal.TryParse(rawPrice.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0m;
    }

    private static bool ParseBool(object? raw, bool defaultValue = false)
    {
        if (raw is null)
        {
            return defaultValue;
        }

        if (raw is JsonElement elem)
        {
            return elem.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => elem.GetString()?.Trim().ToLowerInvariant() is "true" or "1" or "yes",
                _ => defaultValue
            };
        }

        if (raw is bool b) return b;
        return raw.ToString()?.Trim().ToLowerInvariant() is "true" or "1" or "yes";
    }

    private static object SerializeBooking(BookingEntity b)
    {
        return new Dictionary<string, object?>
        {
            ["_id"] = b.Id.ToString(),
            ["id"] = b.Id.ToString(),
            ["houseId"] = b.HouseId.ToString(),
            ["tenantId"] = b.TenantId.ToString(),
            ["ownerId"] = b.OwnerId.ToString(),
            ["ownerfullname"] = b.Owner?.Fullname,
            ["owneremail"] = b.Owner?.Email,
            ["tenantfullname"] = b.Tenant?.Fullname,
            ["tenantemail"] = b.Tenant?.Email,
            ["houseCode"] = b.HouseCode,
            ["city"] = b.City,
            ["state"] = b.State,
            ["street"] = b.Street,
            ["image"] = b.Image,
            ["bookedAt"] = b.BookedAt.UtcDateTime,
            ["createdAt"] = b.BookedAt.UtcDateTime,
            ["ContractInitDay"] = b.ContractInitDay?.UtcDateTime,
            ["leftdays"] = b.LeftDays,
            ["RentPrice"] = b.RentPrice,
            ["rent_price"] = b.RentPrice,
            ["initialAmountToPay"] = b.InitialAmountToPay,
            ["approvalStatus"] = b.ApprovalStatus,
            ["ownerChecked"] = b.OwnerChecked,
            ["OwnerChecked"] = b.OwnerChecked,
            ["contract"] = b.OwnerChecked,
            ["paymentStatus"] = b.PaymentStatus,
            ["paymentstatus"] = b.PaymentStatus,
            ["initialAmountToPayStatus"] = b.PaymentStatus == "paid" ? "Paid" : "Not Paid",
            ["lastPaymentDate"] = b.LastPaymentDate?.UtcDateTime,
            ["lastPaymentStatus"] = b.LastPaymentStatus,
            ["maintenaceRequest"] = b.MaintenaceRequest ?? string.Empty,
            ["maintenaceRequestStatus"] = b.MaintenaceRequestStatus ?? "None",
            ["notification"] = b.Notification ?? string.Empty
        };
    }

    // POST /api/booking/createbooking
    [HttpPost("createbooking")]
    public async Task<IActionResult> PostCreateBooking([FromBody] CreateBookingRequest req)
    {
        try
        {
            Console.WriteLine($"Estoy en BookingController - PostCreateBooking - houseId: {req.HouseId}");

            if (!Guid.TryParse(req.HouseId?.Trim(), out var houseGuid) ||
                !Guid.TryParse(req.TenantId?.Trim(), out var tenantGuid))
            {
                return StatusCode(400, new { message = "Valid houseId and tenantId (UUID) are required" });
            }

            var house = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            var ownerGuid = Guid.TryParse(req.OwnerId?.Trim(), out var parsedOwnerId)
                ? parsedOwnerId
                : house?.OwnerId ?? Guid.Empty;

            if (ownerGuid == Guid.Empty)
            {
                return StatusCode(400, new { message = "Valid ownerId is required" });
            }

            var now = DateTimeOffset.UtcNow;
            var monthlyPrice = req.RentPrice is not null
                ? ParseMonthlyPrice(req.RentPrice)
                : house?.RentPrice ?? 0m;

            var booking = new BookingEntity
            {
                Id = Guid.NewGuid(),
                HouseId = houseGuid,
                TenantId = tenantGuid,
                OwnerId = ownerGuid,
                HouseCode = req.HouseCode?.Trim() ?? house?.HouseCode ?? string.Empty,
                City = req.City?.Trim() ?? house?.City ?? string.Empty,
                State = req.State?.Trim() ?? house?.State ?? string.Empty,
                Street = req.Street?.Trim() ?? house?.Street ?? string.Empty,
                Image = req.Image ?? house?.Image,
                BookedAt = now,
                ContractInitDay = now,
                LeftDays = 0,
                RentPrice = monthlyPrice,
                InitialAmountToPay = 0m,
                ApprovalStatus = "notApplied",
                OwnerChecked = false,
                PaymentStatus = "unpaid",
                MaintenaceRequest = string.Empty,
                MaintenaceRequestStatus = "None",
                Notification = string.Empty
            };

            await _db.Bookings.AddAsync(booking);
            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                newBooking = SerializeBooking(booking),
                message = "Booking Created Successfully .."
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"create booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsDocuments
    [HttpGet("listAllBookingsDocuments")]
    public async Task<IActionResult> GetListAllBookings()
    {
        try
        {
            var bookings = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .OrderByDescending(b => b.BookedAt)
                .Take(12)
                .ToListAsync();

            return StatusCode(200, new
            {
                success = true,
                data = bookings.Select(SerializeBooking).ToList()
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // DELETE /api/booking/delete-Booking/{id}
    [HttpDelete("delete-Booking/{id}")]
    public async Task<IActionResult> DeleteBooking(string id)
    {
        try
        {
            if (Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingGuid);
                if (booking is not null)
                {
                    _db.Bookings.Remove(booking);
                    await _db.SaveChangesAsync();
                }
            }

            return StatusCode(200, new { message = "Booking Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"delete Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/update-Booking/{id}
    [HttpPut("update-Booking/{id}")]
    public async Task<IActionResult> PutUpdateBooking(string id, [FromForm] BookingFormRequest req, IFormFile? image)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                return StatusCode(400, new { message = "Invalid booking id format" });
            }

            var booking = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .FirstOrDefaultAsync(b => b.Id == bookingGuid);

            if (booking is null)
            {
                Console.WriteLine("Booking not found");
                return StatusCode(200, new { message = "Booking Not updated successfully" });
            }

            var uploaded = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploaded);
            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                booking.Image = imagePath;
            }

            if (!string.IsNullOrWhiteSpace(req.Code))
            {
                booking.HouseCode = req.Code.Trim();
            }

            if (!string.IsNullOrWhiteSpace(req.Status))
            {
                booking.ApprovalStatus = req.Status.Trim();
            }

            if (req.RentPrice is not null)
            {
                booking.RentPrice = ParseMonthlyPrice(req.RentPrice);
            }

            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "Booking updated successfully",
                updatedBooking = SerializeBooking(booking)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"update Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/get-single-Booking/{id}
    [HttpGet("get-single-Booking/{id}")]
    public async Task<IActionResult> GetSingleBooking(string id)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                return StatusCode(400, new { message = "Invalid booking id format" });
            }

            var booking = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .FirstOrDefaultAsync(b => b.Id == bookingGuid);

            return StatusCode(200, new
            {
                message = "Single Booking Fetched Successfully",
                Booking = booking is not null ? SerializeBooking(booking) : null
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get single Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsByTenantId/{tenantId}
    [HttpGet("listAllBookingsByTenantId/{tenantId}")]
    public async Task<IActionResult> GetListAllBookingsByTenantId(string tenantId)
    {
        Console.WriteLine($"Estoy en BookingController - GetListAllBookingsByTenantId: {tenantId}");
        try
        {
            if (!Guid.TryParse(tenantId.Trim(), out var tenantGuid))
            {
                return StatusCode(404, new
                {
                    message = "No bookings found for this tenant",
                    total = 0,
                    Bookings = Array.Empty<object>()
                });
            }

            var bookings = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .Where(b => b.TenantId == tenantGuid)
                .OrderByDescending(b => b.BookedAt)
                .Take(12)
                .ToListAsync();

            var serialized = bookings.Select(SerializeBooking).ToList();
            if (serialized.Count == 0)
            {
                return StatusCode(404, new
                {
                    message = "No bookings found for this tenant",
                    total = 0,
                    Bookings = Array.Empty<object>()
                });
            }

            return StatusCode(200, new
            {
                message = "All Bookings fetched successfully",
                total = serialized.Count,
                Bookings = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsByOwnerId/{ownerId}
    [HttpGet("listAllBookingsByOwnerId/{ownerId}")]
    public async Task<IActionResult> GetListAllBookingsByOwnerId(string ownerId)
    {
        Console.WriteLine($"Im at BookingController - GetListAllBookingsByOwnerId: {ownerId}");
        try
        {
            if (string.IsNullOrWhiteSpace(ownerId) || !Guid.TryParse(ownerId.Trim(), out var ownerGuid))
            {
                return BadRequest(new { message = "Valid ownerId is required to fetch houses by owner" });
            }

            var ownerBookings = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .Where(b => b.OwnerId == ownerGuid)
                .OrderByDescending(b => b.BookedAt)
                .Take(12)
                .ToListAsync();

            var serialized = ownerBookings.Select(SerializeBooking).ToList();
            return Ok(new
            {
                message = "Houses fetched successfully for owner",
                total = serialized.Count,
                ownerbooking = serialized
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error fetching houses by owner: {ex}");
            return StatusCode(500, new { message = "Failed to fetch houses for owner", error = ex.Message });
        }
    }

    // PUT /api/booking/updateBookinghousechecked/{id}
    [HttpPut("updateBookinghousechecked/{id}")]
    public async Task<IActionResult> PutUpdateBookingHouseChecked(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                return StatusCode(400, new { message = "Invalid booking id format" });
            }

            var booking = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .FirstOrDefaultAsync(b => b.Id == bookingGuid);

            if (booking is null)
            {
                Console.WriteLine("Booking not found");
                return StatusCode(401, new { message = "Booking Not updated successfully" });
            }

            var monthlyPrice = req.RentPrice is not null
                ? ParseMonthlyPrice(req.RentPrice)
                : booking.RentPrice;

            var today = DateTime.Today;
            var currentDay = today.Day;
            var currentYear = today.Year;
            var currentMonth = today.Month;

            var totalDaysInMonth = DateTime.DaysInMonth(currentYear, currentMonth);
            var dailyRate = totalDaysInMonth > 0 ? monthlyPrice / totalDaysInMonth : 0m;
            var daysLeftInMonth = (totalDaysInMonth - currentDay) + 1;
            var initialAmountToPay = Math.Round(dailyRate * daysLeftInMonth, 2);

            booking.OwnerChecked = req.OwnerChecked is null ? true : ParseBool(req.OwnerChecked, true);
            if (!string.IsNullOrWhiteSpace(req.ApprovalStatus))
            {
                booking.ApprovalStatus = req.ApprovalStatus.Trim();
            }
            booking.RentPrice = monthlyPrice;
            booking.LeftDays = daysLeftInMonth;
            booking.InitialAmountToPay = initialAmountToPay;

            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "Booking updated successfully",
                updatedHousebookedownerChecked = SerializeBooking(booking)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"update Booking house checked api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/bookinghousecreatemaintreq/{id}
    [HttpPut("bookinghousecreatemaintreq/{id}")]
    public async Task<IActionResult> PutBookingHouseCreateMaintReq(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                return StatusCode(400, new { message = "Invalid booking id format" });
            }

            var booking = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .FirstOrDefaultAsync(b => b.Id == bookingGuid);

            if (booking is null)
            {
                Console.WriteLine("Booking not found");
                return StatusCode(401, new { message = "Booking Not updated successfully" });
            }

            booking.MaintenaceRequest = req.MaintenaceRequest;
            if (string.IsNullOrWhiteSpace(booking.MaintenaceRequestStatus) || booking.MaintenaceRequestStatus == "None")
            {
                booking.MaintenaceRequestStatus = "Pending";
            }

            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "Booking updated successfully",
                maintenaceRequestCreated = true,
                maintenaceRequestUpdated = SerializeBooking(booking)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"create maintenance request api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/bookingupdatemaintreq/{id}
    [HttpPut("bookingupdatemaintreq/{id}")]
    public async Task<IActionResult> PutBookingUpdateMaintReq(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            if (!Guid.TryParse(id.Trim(), out var bookingGuid))
            {
                return StatusCode(400, new { message = "Invalid booking id format" });
            }

            var booking = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .FirstOrDefaultAsync(b => b.Id == bookingGuid);

            if (booking is null)
            {
                Console.WriteLine("Booking not found");
                return StatusCode(401, new { message = "Booking Not updated successfully" });
            }

            if (req.MaintenaceRequest is not null)
            {
                booking.MaintenaceRequest = req.MaintenaceRequest;
            }
            if (req.MaintenaceRequestStatus is not null)
            {
                booking.MaintenaceRequestStatus = req.MaintenaceRequestStatus;
            }

            await _db.SaveChangesAsync();

            return StatusCode(200, new
            {
                message = "Booking updated successfully",
                maintenaceRequestUpdated = SerializeBooking(booking)
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"update maintenance request api issue : {ex.Message}", error = ex.Message });
        }
    }
}