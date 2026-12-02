// Models/Entities.cs
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HouseRenting.Postgres.Api.Models;

[Table("users")]
public class UserEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(200)]
    [Column("fullname")]
    public string Fullname { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    [Column("email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [Column("password_hash")]
    public string PasswordHash { get; set; } = string.Empty;

    [Required]
    [MaxLength(32)]
    [Column("role")]
    public string Role { get; set; } = "tenant";

    [Required]
    [MaxLength(32)]
    [Column("phone")]
    public string Phone { get; set; } = string.Empty;


    [Required]
    [MaxLength(200)]
    [Column("image")]
    public string? Image { get; set; }= string.Empty;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<HouseEntity> OwnedHouses { get; set; } = new List<HouseEntity>();
    public ICollection<BookingEntity> TenantBookings { get; set; } = new List<BookingEntity>();
    public ICollection<BookingEntity> OwnerBookings { get; set; } = new List<BookingEntity>();
}

[Table("houses")]
public class HouseEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(100)]
    [Column("house_code")]
    public string HouseCode { get; set; } = string.Empty;

    [Required]
    [Column("owner_id")]
    public Guid OwnerId { get; set; }

    [Required]
    [MaxLength(200)]
    [Column("owner_fullname")]
    public string OwnerFullname { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    [Column("owner_email")]
    public string OwnerEmail { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    [Column("city")]
    public string City { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    [Column("state")]
    public string State { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    [Column("street")]
    public string Street { get; set; } = string.Empty;

    [Column("rent_price", TypeName = "numeric(12,2)")]
    public decimal RentPrice { get; set; }

    [Column("image")]
    public string? Image { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [ForeignKey(nameof(OwnerId))]
    public UserEntity? Owner { get; set; }

    public ICollection<BookingEntity> Bookings { get; set; } = new List<BookingEntity>();
}

[Table("bookings")]
public class BookingEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [Column("house_id")]
    public Guid HouseId { get; set; }

    [Required]
    [Column("tenant_id")]
    public Guid TenantId { get; set; }

    [Required]
    [Column("owner_id")]
    public Guid OwnerId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("house_code")]
    public string HouseCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    [Column("city")]
    public string City { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    [Column("state")]
    public string State { get; set; } = string.Empty;

    [Required]
    [MaxLength(255)]
    [Column("street")]
    public string Street { get; set; } = string.Empty;

    [Column("image")]
    public string? Image { get; set; }

    [Column("booked_at")]
    public DateTimeOffset BookedAt { get; set; } = DateTimeOffset.UtcNow;

    [Column("contract_init_day")]
    public DateTimeOffset? ContractInitDay { get; set; }

    [Column("left_days")]
    public int LeftDays { get; set; } = 30;

    [Column("rent_price", TypeName = "numeric(12,2)")]
    public decimal RentPrice { get; set; }

    [Column("initial_amount_to_pay", TypeName = "numeric(12,2)")]
    public decimal InitialAmountToPay { get; set; }

    [Required]
    [MaxLength(64)]
    [Column("approval_status")]
    public string ApprovalStatus { get; set; } = "notApplied";

    [Column("owner_checked")]
    public bool OwnerChecked { get; set; }

    [Required]
    [MaxLength(64)]
    [Column("payment_status")]
    public string PaymentStatus { get; set; } = "unpaid";

    [Column("last_payment_date")]
    public DateTimeOffset? LastPaymentDate { get; set; }

    [MaxLength(64)]
    [Column("last_payment_status")]
    public string? LastPaymentStatus { get; set; }

    [Column("maintenace_request")]
    public string? MaintenaceRequest { get; set; }

    [MaxLength(64)]
    [Column("maintenace_request_status")]
    public string? MaintenaceRequestStatus { get; set; }

    [Column("notification")]
    public string? Notification { get; set; }

    [MaxLength(255)]
    [Column("stripe_session_id")]
    public string? StripeSessionId { get; set; }

    [ForeignKey(nameof(HouseId))]
    public HouseEntity? House { get; set; }

    [ForeignKey(nameof(TenantId))]
    public UserEntity? Tenant { get; set; }

    [ForeignKey(nameof(OwnerId))]
    public UserEntity? Owner { get; set; }
}