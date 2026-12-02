// Controllers/AgentController.cs

using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HouseRenting.Postgres.Api.Data;
using HouseRenting.Postgres.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Controllers;

[ApiController]
[Route("api/agent")]
public class AgentController(AppDbContext db, IConfiguration configuration) : ControllerBase
{
    private const int MaxMessageLength = 2000;
    private const int MaxThreadIdLength = 120;
    private const int MaxToolIterations = 6;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private static readonly ConcurrentDictionary<string, ThreadCheckpointState> ThreadStates = new();

    private readonly AppDbContext _db = db;
    private readonly IConfiguration _configuration = configuration;
    private readonly string? _openRouterApiKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY")
        ?? configuration["OpenRouter:ApiKey"];
    private readonly string _openRouterModel = Environment.GetEnvironmentVariable("OPENROUTER_MODEL")
        ?? configuration["OpenRouter:Model"]
        ?? "meta-llama/llama-3.3-70b-instruct";
    private readonly string? _defaultTenantId = Environment.GetEnvironmentVariable("DEFAULT_TENANT_ID")
        ?? configuration["AgentSettings:DefaultTenantId"];

    public sealed class AgentTurnRequest
    {
        [JsonPropertyName("thread_id")]
        public string? ThreadId { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("decision")]
        public JsonElement? Decision { get; set; }

        [JsonPropertyName("tenant_id")]
        public string? TenantId { get; set; }
    }

    private sealed class ThreadCheckpointState
    {
        public string TenantId { get; set; } = string.Empty;
        public List<Dictionary<string, object?>> Messages { get; set; } = new();
        public PendingBookingInterrupt? PendingInterrupt { get; set; }
    }

    private sealed class PendingBookingInterrupt
    {
        public string ToolCallId { get; set; } = string.Empty;
        public string HouseId { get; set; } = string.Empty;
        public string TenantId { get; set; } = "unknown";
        public string CheckInDate { get; set; } = string.Empty;
        public string CheckOutDate { get; set; } = string.Empty;
    }

    private sealed record ResolvedTenant(
        Guid? TenantId,
        string? TenantFullName,
        string? TenantEmail
    );

    private static bool TryParseDecision(JsonElement? decisionElement, out bool approved)
    {
        approved = false;
        if (!decisionElement.HasValue || decisionElement.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return false;
        }

        var elem = decisionElement.Value;
        if (elem.ValueKind == JsonValueKind.String)
        {
            var str = elem.GetString();
            if (str == "approve")
            {
                approved = true;
                return true;
            }
            if (str == "reject")
            {
                approved = false;
                return true;
            }
            return false;
        }

        if (elem.ValueKind == JsonValueKind.Object &&
            elem.TryGetProperty("approved", out var approvedProp) &&
            (approvedProp.ValueKind == JsonValueKind.True || approvedProp.ValueKind == JsonValueKind.False))
        {
            approved = approvedProp.GetBoolean();
            return true;
        }

        return false;
    }

    private async Task<ResolvedTenant> ResolveTenantInfoAsync(string? rawTenantId)
    {
        if (!string.IsNullOrWhiteSpace(rawTenantId) && Guid.TryParse(rawTenantId.Trim(), out var explicitGuid))
        {
            var userById = await _db.Users.FirstOrDefaultAsync(u => u.Id == explicitGuid);
            if (userById is not null)
            {
                return new ResolvedTenant(userById.Id, userById.Fullname, userById.Email);
            }
        }

        var defaultId = _defaultTenantId?.Trim();
        if (!string.IsNullOrWhiteSpace(defaultId) && Guid.TryParse(defaultId, out var defaultGuid))
        {
            var defaultUser = await _db.Users.FirstOrDefaultAsync(u => u.Id == defaultGuid);
            if (defaultUser is not null)
            {
                return new ResolvedTenant(defaultUser.Id, defaultUser.Fullname, defaultUser.Email);
            }
        }

        var fallbackTenant = await _db.Users
            .OrderBy(u => u.Role.ToLower() == "tenant" ? 0 : 1)
            .ThenBy(u => u.CreatedAt)
            .FirstOrDefaultAsync();

        if (fallbackTenant is not null)
        {
            return new ResolvedTenant(fallbackTenant.Id, fallbackTenant.Fullname, fallbackTenant.Email);
        }

        return new ResolvedTenant(null, null, null);
    }

    private async Task<HouseEntity?> FindHouseByIdOrCodeAsync(string houseIdentifier)
    {
        var trimmed = houseIdentifier.Trim();
        if (Guid.TryParse(trimmed, out var houseGuid))
        {
            var byId = await _db.Houses.FirstOrDefaultAsync(h => h.Id == houseGuid);
            if (byId is not null)
            {
                return byId;
            }
        }

        var normalizedCode = trimmed.ToLowerInvariant();
        return await _db.Houses
            .FirstOrDefaultAsync(h => h.HouseCode.ToLower() == normalizedCode);
    }

    private async Task<string> ExecuteListHousesAsync(int limit)
    {
        var clampedLimit = Math.Clamp(limit, 1, 25);

        var houses = await _db.Houses
            .OrderByDescending(h => h.CreatedAt)
            .Take(clampedLimit)
            .Select(h => new
            {
                _id = h.Id.ToString(),
                id = h.Id.ToString(),
                houseCode = h.HouseCode,
                city = h.City,
                state = h.State,
                RentPrice = h.RentPrice
            })
            .ToListAsync();

        return JsonSerializer.Serialize(houses);
    }

    private async Task<(string ToolOutput, string? CreatedBookingId, string? CreatedTenantId)> ExecuteApprovedBookingAsync(
        PendingBookingInterrupt pending,
        string effectiveTenantId
    )
    {
        var house = await FindHouseByIdOrCodeAsync(pending.HouseId);
        if (house is null)
        {
            return (
                JsonSerializer.Serialize(new
                {
                    status = "error",
                    message = $"House not found for identifier \"{pending.HouseId}\"."
                }),
                null,
                null
            );
        }

        var tenantInfo = await ResolveTenantInfoAsync(effectiveTenantId);
        if (tenantInfo.TenantId is null || tenantInfo.TenantId == Guid.Empty)
        {
            return (
                JsonSerializer.Serialize(new
                {
                    status = "error",
                    message = "Valid tenant user record is required in PostgreSQL to create a booking."
                }),
                null,
                null
            );
        }

        var hasCheckIn = DateTimeOffset.TryParse(
            pending.CheckInDate,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var checkIn
        );
        var hasCheckOut = DateTimeOffset.TryParse(
            pending.CheckOutDate,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var checkOut
        );

        var rentalDays = (hasCheckIn && hasCheckOut)
            ? Math.Max(0, (int)Math.Round((checkOut - checkIn).TotalDays))
            : 0;

        var nightlyRate = house.RentPrice;
        var totalAmount = nightlyRate * Math.Max(1, rentalDays);

        var now = DateTimeOffset.UtcNow;
        var notificationText = $"Stay {pending.CheckInDate} to {pending.CheckOutDate}";
        if (notificationText.Length > 100)
        {
            notificationText = notificationText[..100];
        }

        var newBooking = new BookingEntity
        {
            Id = Guid.NewGuid(),
            HouseId = house.Id,
            TenantId = tenantInfo.TenantId.Value,
            OwnerId = house.OwnerId,
            HouseCode = house.HouseCode,
            City = house.City,
            State = house.State,
            Street = house.Street,
            Image = house.Image,
            BookedAt = now,
            ContractInitDay = hasCheckIn ? checkIn : now,
            LeftDays = rentalDays,
            RentPrice = nightlyRate,
            InitialAmountToPay = totalAmount,
            ApprovalStatus = "notApplied",
            OwnerChecked = false,
            PaymentStatus = "unpaid",
            Notification = notificationText
        };

        await _db.Bookings.AddAsync(newBooking);
        await _db.SaveChangesAsync();

        var bookingIdStr = newBooking.Id.ToString();
        var tenantIdStr = tenantInfo.TenantId.Value.ToString();

        return (
            JsonSerializer.Serialize(new
            {
                status = "created",
                bookingId = bookingIdStr,
                tenantId = tenantIdStr,
                houseCode = house.HouseCode,
                paymentStatus = "unpaid"
            }),
            bookingIdStr,
            tenantIdStr
        );
    }

    private static List<object> BuildToolDefinitions()
    {
        return new List<object>
        {
            new
            {
                type = "function",
                function = new
                {
                    name = "list_houses",
                    description = "List available rental houses from PostgreSQL.",
                    parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            limit = new
                            {
                                type = "integer",
                                minimum = 1,
                                maximum = 25,
                                description = "Maximum number of houses to return (default 5)"
                            }
                        }
                    }
                }
            },
            new
            {
                type = "function",
                function = new
                {
                    name = "create_booking",
                    description = "Create a house booking in PostgreSQL after human approval using a house ID (UUID) or houseCode.",
                    parameters = new
                    {
                        type = "object",
                        required = new[] { "house_id", "check_in_date", "check_out_date" },
                        properties = new
                        {
                            house_id = new { type = "string", description = "House UUID or houseCode such as ARTPTO05" },
                            tenant_id = new { type = "string", description = "Tenant User UUID if provided, otherwise 'unknown'" },
                            check_in_date = new { type = "string", description = "Check-in date in YYYY-MM-DD format" },
                            check_out_date = new { type = "string", description = "Check-out date in YYYY-MM-DD format" }
                        }
                    }
                }
            }
        };
    }

    private async Task<JsonElement> CallOpenRouterAsync(List<Dictionary<string, object?>> conversationMessages)
    {
        var payload = new Dictionary<string, object?>
        {
            ["model"] = _openRouterModel,
            ["temperature"] = 0,
            ["max_tokens"] = 512,
            ["messages"] = conversationMessages,
            ["tools"] = BuildToolDefinitions()
        };

        var jsonBody = JsonSerializer.Serialize(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _openRouterApiKey);
        request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        using var response = await Http.SendAsync(request);
        var responseText = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OpenRouter API error ({(int)response.StatusCode}): {responseText}");
        }

        using var doc = JsonDocument.Parse(responseText);
        return doc.RootElement.Clone();
    }

    // POST /api/agent/create-checkout-session
    [HttpPost("create-checkout-session")]
    public async Task<IActionResult> CreateCheckoutSessionViaAgent(
        [FromBody] PaymentsController.CreateCheckoutSessionRequest request
    )
    {
        var payments = new PaymentsController(_db, _configuration);
        return await payments.CreateCheckoutSession(request);
    }

    // POST /api/agent/turn
    [HttpPost("turn")]
    public async Task<IActionResult> Turn([FromBody] AgentTurnRequest? body)
    {
        string? scopedThreadIdForError = null;
        try
        {
            var hasDecision = body?.Decision is not null &&
                              body.Decision.Value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;

            if (body is null || string.IsNullOrWhiteSpace(body.ThreadId))
            {
                return BadRequest(new { message = "thread_id is required" });
            }

            var trimmedThreadId = body.ThreadId.Trim();
            if (trimmedThreadId.Length > MaxThreadIdLength)
            {
                return BadRequest(new { message = $"thread_id exceeds {MaxThreadIdLength} character limit" });
            }

            if (body.Message is not null && body.Message.Length > MaxMessageLength)
            {
                return BadRequest(new { message = $"message exceeds {MaxMessageLength} character limit" });
            }

            var trimmedMessage = body.Message?.Trim() ?? string.Empty;
            if (!hasDecision && string.IsNullOrWhiteSpace(trimmedMessage))
            {
                return BadRequest(new { message = "message is required when decision is not provided" });
            }

            bool approved = false;
            if (hasDecision && !TryParseDecision(body.Decision, out approved))
            {
                return BadRequest(new
                {
                    message = "Invalid decision payload. Expected \"approve\", \"reject\", or { approved: boolean }."
                });
            }

            if (string.IsNullOrWhiteSpace(_openRouterApiKey))
            {
                return StatusCode(500, new { message = "OPENROUTER_API_KEY is required to initialize the rental agent." });
            }

            // Resolve tenant context (from header/body if valid UUID, or ResolveTenantInfoAsync fallback)
            var headerTenantId = Request.Headers["X-Tenant-Id"].FirstOrDefault()?.Trim();
            var candidateTenantId = !string.IsNullOrWhiteSpace(headerTenantId)
                ? headerTenantId
                : body.TenantId?.Trim();

            var resolved = await ResolveTenantInfoAsync(candidateTenantId);
            var verifiedTenantId = resolved.TenantId?.ToString();

            if (string.IsNullOrWhiteSpace(verifiedTenantId))
            {
                Console.Error.WriteLine("Rejected agent turn due to missing tenant context");
                return Unauthorized(new { message = "Authenticated tenant context required" });
            }

            var scopedThreadId = trimmedThreadId.StartsWith($"{verifiedTenantId}::", StringComparison.Ordinal)
                ? trimmedThreadId
                : $"{verifiedTenantId}::{trimmedThreadId}";
            scopedThreadIdForError = scopedThreadId;

            var state = ThreadStates.GetOrAdd(scopedThreadId, _ => new ThreadCheckpointState
            {
                TenantId = verifiedTenantId,
                Messages = new List<Dictionary<string, object?>>
                {
                    new()
                    {
                        ["role"] = "system",
                        ["content"] = "You are a concise rental assistant. Use list_houses for lookups and create_booking when asked to book a house."
                    }
                }
            });

            if (!string.IsNullOrEmpty(state.TenantId) && state.TenantId != verifiedTenantId)
            {
                return StatusCode(403, new { message = "Forbidden: thread belongs to another tenant" });
            }

            string? createdBookingId = null;
            string? createdTenantId = null;

            if (hasDecision)
            {
                if (state.PendingInterrupt is null)
                {
                    return Conflict(new { message = "No interrupted workflow found for this thread to resume" });
                }

                var pending = state.PendingInterrupt;
                state.PendingInterrupt = null;

                string toolResultJson;
                if (!approved)
                {
                    toolResultJson = JsonSerializer.Serialize(new
                    {
                        status = "rejected",
                        message = "Booking creation was rejected by the user; no database record was created."
                    });
                }
                else
                {
                    var (bookingJson, bId, tId) = await ExecuteApprovedBookingAsync(pending, verifiedTenantId);
                    toolResultJson = bookingJson;
                    createdBookingId = bId;
                    createdTenantId = tId;
                }

                state.Messages.Add(new Dictionary<string, object?>
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = pending.ToolCallId,
                    ["content"] = toolResultJson
                });
            }
            else
            {
                state.Messages.Add(new Dictionary<string, object?>
                {
                    ["role"] = "user",
                    ["content"] = trimmedMessage
                });
            }

            for (var step = 0; step < MaxToolIterations; step++)
            {
                var completion = await CallOpenRouterAsync(state.Messages);
                var messageElem = completion
                    .GetProperty("choices")[0]
                    .GetProperty("message");

                var assistantContent = messageElem.TryGetProperty("content", out var contentProp) &&
                                       contentProp.ValueKind == JsonValueKind.String
                    ? contentProp.GetString() ?? string.Empty
                    : string.Empty;

                var hasToolCalls = messageElem.TryGetProperty("tool_calls", out var toolCallsProp) &&
                                   toolCallsProp.ValueKind == JsonValueKind.Array &&
                                   toolCallsProp.GetArrayLength() > 0;

                if (!hasToolCalls)
                {
                    state.Messages.Add(new Dictionary<string, object?>
                    {
                        ["role"] = "assistant",
                        ["content"] = assistantContent
                    });

                    var responsePayload = new Dictionary<string, object?>
                    {
                        ["thread_id"] = scopedThreadId,
                        ["status"] = "completed",
                        ["interrupts"] = Array.Empty<object>(),
                        ["reply"] = assistantContent
                    };

                    if (!string.IsNullOrEmpty(createdBookingId))
                    {
                        responsePayload["booking_id"] = createdBookingId;
                    }
                    if (!string.IsNullOrEmpty(createdTenantId))
                    {
                        responsePayload["tenant_id"] = createdTenantId;
                    }

                    return Ok(responsePayload);
                }

                var serializedToolCalls = JsonSerializer.Deserialize<List<object>>(toolCallsProp.GetRawText()) ?? new List<object>();
                state.Messages.Add(new Dictionary<string, object?>
                {
                    ["role"] = "assistant",
                    ["content"] = assistantContent,
                    ["tool_calls"] = serializedToolCalls
                });

                foreach (var toolCall in toolCallsProp.EnumerateArray())
                {
                    var callId = toolCall.TryGetProperty("id", out var idProp)
                        ? idProp.GetString() ?? Guid.NewGuid().ToString("N")
                        : Guid.NewGuid().ToString("N");
                    var fnElem = toolCall.GetProperty("function");
                    var fnName = fnElem.GetProperty("name").GetString() ?? string.Empty;
                    var rawArgs = fnElem.TryGetProperty("arguments", out var argsProp) && argsProp.ValueKind == JsonValueKind.String
                        ? argsProp.GetString() ?? "{}"
                        : "{}";

                    using var argsDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs);
                    var argsRoot = argsDoc.RootElement;

                    if (fnName == "list_houses")
                    {
                        var limit = 5;
                        if (argsRoot.TryGetProperty("limit", out var limitProp) && limitProp.TryGetInt32(out var parsedLimit))
                        {
                            limit = parsedLimit;
                        }

                        var housesJson = await ExecuteListHousesAsync(limit);
                        state.Messages.Add(new Dictionary<string, object?>
                        {
                            ["role"] = "tool",
                            ["tool_call_id"] = callId,
                            ["content"] = housesJson
                        });
                    }
                    else if (fnName == "create_booking")
                    {
                        var houseId = argsRoot.TryGetProperty("house_id", out var hProp) ? hProp.GetString() ?? string.Empty : string.Empty;
                        var argTenantId = argsRoot.TryGetProperty("tenant_id", out var tProp) ? tProp.GetString() ?? "unknown" : "unknown";
                        var checkIn = argsRoot.TryGetProperty("check_in_date", out var ciProp) ? ciProp.GetString() ?? string.Empty : string.Empty;
                        var checkOut = argsRoot.TryGetProperty("check_out_date", out var coProp) ? coProp.GetString() ?? string.Empty : string.Empty;

                        var effectiveTenant = !string.IsNullOrWhiteSpace(verifiedTenantId) ? verifiedTenantId : argTenantId;

                        state.PendingInterrupt = new PendingBookingInterrupt
                        {
                            ToolCallId = callId,
                            HouseId = houseId,
                            TenantId = effectiveTenant,
                            CheckInDate = checkIn,
                            CheckOutDate = checkOut
                        };

                        return Ok(new
                        {
                            thread_id = scopedThreadId,
                            status = "interrupted",
                            interrupts = new object[]
                            {
                                new
                                {
                                    action = "create_booking",
                                    args = new
                                    {
                                        house_id = houseId,
                                        tenant_id = effectiveTenant,
                                        check_in_date = checkIn,
                                        check_out_date = checkOut
                                    }
                                }
                            },
                            reply = string.Empty
                        });
                    }
                    else
                    {
                        state.Messages.Add(new Dictionary<string, object?>
                        {
                            ["role"] = "tool",
                            ["tool_call_id"] = callId,
                            ["content"] = JsonSerializer.Serialize(new { error = $"Unknown tool: {fnName}" })
                        });
                    }
                }
            }

            return Ok(new
            {
                thread_id = scopedThreadId,
                status = "completed",
                interrupts = Array.Empty<object>(),
                reply = "Reached maximum tool execution steps."
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to process agent turn (thread={scopedThreadIdForError}): {ex}");
            return StatusCode(500, new { message = "Failed to process agent turn" });
        }
    }
}