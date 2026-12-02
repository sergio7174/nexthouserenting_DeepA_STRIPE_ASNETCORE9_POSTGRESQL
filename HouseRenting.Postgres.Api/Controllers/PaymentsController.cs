// Controllers/PaymentsController.cs

using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly string? _stripeSecretKey;
    private readonly string _clientUrl;

    public PaymentsController(AppDbContext db, IConfiguration configuration)
    {
        _db = db;
        _stripeSecretKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY")
            ?? configuration["StripeSettings:SecretKey"];
        _clientUrl = Environment.GetEnvironmentVariable("CLIENT_URL")
            ?? configuration["StripeSettings:ClientUrl"]
            ?? "http://localhost:3000";
    }

    public sealed class CreateCheckoutSessionRequest
    {
        public string? BookingId { get; set; }
    }

    // POST /api/payments/create-checkout-session
    [HttpPost("create-checkout-session")]
    public async Task<IActionResult> CreateCheckoutSession([FromBody] CreateCheckoutSessionRequest request)
    {
        Console.WriteLine("Im at PaymentsController - CreateCheckoutSession");
        Console.WriteLine($"Stripe initialized: {!string.IsNullOrWhiteSpace(_stripeSecretKey)}");

        try
        {
            if (string.IsNullOrWhiteSpace(_stripeSecretKey))
            {
                return StatusCode(500, new { message = "STRIPE_SECRET_KEY is not configured" });
            }

            var bookingId = request.BookingId?.Trim();
            Console.WriteLine($"CreateCheckoutSession - bookingId/tenantId arg: {bookingId}");
            if (string.IsNullOrWhiteSpace(bookingId))
            {
                return StatusCode(400, new { message = "bookingId is required" });
            }

            if (!Guid.TryParse(bookingId, out var parsedGuid))
            {
                return StatusCode(404, new { message = "Booking not found" });
            }

            var bookings = await _db.Bookings
                .Include(b => b.House)
                .Where(b => b.TenantId == parsedGuid)
                .OrderByDescending(b => b.BookedAt)
                .ToListAsync();

            if (bookings.Count == 0)
            {
                var byId = await _db.Bookings
                    .Include(b => b.House)
                    .FirstOrDefaultAsync(b => b.Id == parsedGuid);

                if (byId is not null)
                {
                    bookings.Add(byId);
                }
            }

            Console.WriteLine($"CreateCheckoutSession - bookings matched: {bookings.Count}");

            if (bookings.Count == 0)
            {
                return StatusCode(404, new { message = "Booking not found" });
            }

            var targetBooking = bookings[0];
            var house = targetBooking.House ?? await _db.Houses.FirstOrDefaultAsync(h => h.Id == targetBooking.HouseId);

            var houseIdStr = targetBooking.HouseId.ToString();
            var bookingHouseCode = targetBooking.HouseCode;

            Console.WriteLine($"CreateCheckoutSession - houseIdStr: {houseIdStr}");
            Console.WriteLine($"CreateCheckoutSession - targetBooking.HouseCode: {bookingHouseCode}");

            var houseRentPrice = house is not null ? (double)house.RentPrice : 0d;
            var rentPrice = (double)targetBooking.RentPrice;
            var initialAmount = (double)targetBooking.InitialAmountToPay;

            var nightlyRate = initialAmount > 0
                ? initialAmount
                : rentPrice > 0
                    ? rentPrice
                    : houseRentPrice > 0
                        ? houseRentPrice
                        : 100d;

            var unitAmountCents = (long)Math.Round(nightlyRate * 100d);

            var houseCode = house?.HouseCode;
            var label = !string.IsNullOrWhiteSpace(houseCode)
                ? houseCode
                : !string.IsNullOrWhiteSpace(bookingHouseCode)
                    ? bookingHouseCode
                    : houseIdStr;

            var bookingOidStr = targetBooking.Id.ToString();

            StripeConfiguration.ApiKey = _stripeSecretKey;

            var options = new SessionCreateOptions
            {
                Mode = "payment",
                LineItems = new List<SessionLineItemOptions>
                {
                    new()
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = "usd",
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = $"House Booking ({label})"
                            },
                            UnitAmount = unitAmountCents
                        },
                        Quantity = 1
                    }
                },
                Metadata = new Dictionary<string, string>
                {
                    { "bookingId", bookingOidStr }
                },
                SuccessUrl = $"{_clientUrl}/booking/success?session_id={{CHECKOUT_SESSION_ID}}",
                CancelUrl = $"{_clientUrl}/booking/cancel?booking_id={bookingOidStr}"
            };

            var service = new SessionService();
            var session = await service.CreateAsync(options);

            var nowUtc = DateTimeOffset.UtcNow;
            targetBooking.PaymentStatus = "paid";
            targetBooking.LastPaymentStatus = "Completed";
            targetBooking.LastPaymentDate = nowUtc;

            await _db.SaveChangesAsync();

            return Ok(new
            {
                url = session.Url,
                sessionId = session.Id
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Stripe checkout error: {ex}");
            return StatusCode(500, new { message = "Failed to create checkout session" });
        }
    }
}