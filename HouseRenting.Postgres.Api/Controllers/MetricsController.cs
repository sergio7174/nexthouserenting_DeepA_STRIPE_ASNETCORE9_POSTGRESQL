// Controllers/MetricsController.cs

using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/metrics")]
public class MetricsController(AppDbContext db) : ControllerBase
{
    private readonly AppDbContext _db = db;

    private static object SerializeHouseItem(HouseEntity h)
    {
        return new Dictionary<string, object?>
        {
            ["_id"] = h.Id.ToString(),
            ["id"] = h.Id.ToString(),
            ["houseCode"] = h.HouseCode,
            ["ownerId"] = h.OwnerId.ToString(),
            ["ownerfullname"] = h.OwnerFullname,
            ["owneremail"] = h.OwnerEmail,
            ["city"] = h.City,
            ["state"] = h.State,
            ["street"] = h.Street,
            ["RentPrice"] = h.RentPrice,
            ["rent_price"] = h.RentPrice,
            ["image"] = h.Image,
            ["createdAt"] = h.CreatedAt.UtcDateTime
        };
    }

    private static object SerializeBookingItem(BookingEntity b)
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

    // GET /api/metrics
    [HttpGet]
    public async Task<IActionResult> GetDashboardStats()
    {
        try
        {
            var users = await _db.Users
                .Select(u => u.Role)
                .ToListAsync();

            int tenants = 0;
            int admins = 0;
            int owners = 0;

            foreach (var rawRole in users)
            {
                var role = rawRole.Trim();
                if (string.Equals(role, "Tenant", StringComparison.OrdinalIgnoreCase))
                {
                    tenants++;
                }
                else if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    admins++;
                }
                else if (string.Equals(role, "Owner", StringComparison.OrdinalIgnoreCase))
                {
                    owners++;
                }
            }

            var activeUsersCount = tenants + admins + owners;

            var activeContracts = await _db.Bookings
                .CountAsync(b => b.OwnerChecked);

            var incomingFundsDecimal = await _db.Bookings
                .Where(b => b.PaymentStatus.ToLower() == "paid" || b.LastPaymentStatus == "Completed")
                .SumAsync(b => (decimal?)b.RentPrice) ?? 0m;

            var incomingFunds = (double)incomingFundsDecimal;

            var maintenanceRequests = await _db.Bookings
                .CountAsync(b => b.MaintenaceRequestStatus != null &&
                    (b.MaintenaceRequestStatus == "Pending" || b.MaintenaceRequestStatus == "In Progress"));

            Console.WriteLine($"MetricsController - GetDashboardStats - maintenanceRequests: {maintenanceRequests}");
            Console.WriteLine($"MetricsController - GetDashboardStats - incomingFunds: {incomingFunds}");
            Console.WriteLine($"MetricsController - GetDashboardStats - tenants: {tenants}");
            Console.WriteLine($"MetricsController - GetDashboardStats - admins: {admins}");
            Console.WriteLine($"MetricsController - GetDashboardStats - owners: {owners}");
            Console.WriteLine($"MetricsController - GetDashboardStats - activeContracts: {activeContracts}");
            Console.WriteLine($"MetricsController - GetDashboardStats - activeUsersCount: {activeUsersCount}");

            var stats = new
            {
                tenants,
                admins,
                owners,
                activeContracts,
                incomingFunds,
                maintenanceRequests,
                activeUsersCount
            };

            return Ok(new { success = true, data = stats });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching dashboard data",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-created
    [HttpGet("latest-created")]
    public async Task<IActionResult> GetLatestCreatedHouses()
    {
        try
        {
            var latestHouses = await _db.Houses
                .OrderByDescending(h => h.CreatedAt)
                .Take(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestHouses.Select(SerializeHouseItem).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching latest created houses",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-booked
    [HttpGet("latest-booked")]
    public async Task<IActionResult> GetLatestBookedHouses()
    {
        try
        {
            var latestBookings = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .OrderByDescending(b => b.BookedAt)
                .Take(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestBookings.Select(SerializeBookingItem).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching latest booked houses",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-maintenance
    [HttpGet("latest-maintenance")]
    public async Task<IActionResult> GetLatestMaintenanceRequests()
    {
        Console.WriteLine("MetricsController - GetLatestMaintenanceRequests");
        try
        {
            var latestRequests = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .Where(b => b.MaintenaceRequestStatus != null && b.MaintenaceRequestStatus != "None")
                .OrderByDescending(b => b.BookedAt)
                .Take(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestRequests.Select(SerializeBookingItem).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching maintenance requests",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/all-maintenance-request
    [HttpGet("all-maintenance-request")]
    public async Task<IActionResult> GetAllMaintenanceRequests()
    {
        Console.WriteLine("MetricsController - GetAllMaintenanceRequests");
        try
        {
            var allRequests = await _db.Bookings
                .Include(b => b.Owner)
                .Include(b => b.Tenant)
                .Where(b => b.MaintenaceRequestStatus != null && b.MaintenaceRequestStatus != "None")
                .OrderByDescending(b => b.BookedAt)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = allRequests.Select(SerializeBookingItem).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching maintenance requests",
                error = ex.Message
            });
        }
    }
}