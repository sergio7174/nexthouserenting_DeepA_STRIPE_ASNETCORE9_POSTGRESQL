// Data/AppDbContext.cs

using HouseRenting.Postgres.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HouseRenting.Postgres.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<HouseEntity> Houses => Set<HouseEntity>();
    public DbSet<BookingEntity> Bookings => Set<BookingEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Fullname).HasColumnName("fullname").IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").IsRequired();
            entity.Property(e => e.PasswordHash).HasColumnName("password_hash").IsRequired();
            entity.Property(e => e.Role).HasColumnName("role").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(e => e.Email).IsUnique();
        });

        modelBuilder.Entity<HouseEntity>(entity =>
        {
            entity.ToTable("houses");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.HouseCode).HasColumnName("house_code").IsRequired();
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.OwnerFullname).HasColumnName("owner_fullname");
            entity.Property(e => e.OwnerEmail).HasColumnName("owner_email");
            entity.Property(e => e.City).HasColumnName("city");
            entity.Property(e => e.State).HasColumnName("state");
            entity.Property(e => e.Street).HasColumnName("street");
            entity.Property(e => e.RentPrice).HasColumnName("rent_price").HasColumnType("numeric(12,2)");
            entity.Property(e => e.Image).HasColumnName("image");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(e => e.HouseCode).IsUnique();
        });

        modelBuilder.Entity<BookingEntity>(entity =>
        {
            entity.ToTable("bookings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.HouseId).HasColumnName("house_id");
            entity.Property(e => e.TenantId).HasColumnName("tenant_id");
            entity.Property(e => e.OwnerId).HasColumnName("owner_id");
            entity.Property(e => e.HouseCode).HasColumnName("house_code");
            entity.Property(e => e.City).HasColumnName("city");
            entity.Property(e => e.State).HasColumnName("state");
            entity.Property(e => e.Street).HasColumnName("street");
            entity.Property(e => e.Image).HasColumnName("image");
            entity.Property(e => e.BookedAt).HasColumnName("booked_at");
            entity.Property(e => e.ContractInitDay).HasColumnName("contract_init_day");
            entity.Property(e => e.LeftDays).HasColumnName("left_days");
            entity.Property(e => e.RentPrice).HasColumnName("rent_price").HasColumnType("numeric(12,2)");
            entity.Property(e => e.InitialAmountToPay).HasColumnName("initial_amount_to_pay").HasColumnType("numeric(12,2)");
            entity.Property(e => e.ApprovalStatus).HasColumnName("approval_status");
            entity.Property(e => e.OwnerChecked).HasColumnName("owner_checked");
            entity.Property(e => e.PaymentStatus).HasColumnName("payment_status");
            entity.Property(e => e.LastPaymentDate).HasColumnName("last_payment_date");
            entity.Property(e => e.LastPaymentStatus).HasColumnName("last_payment_status");
            entity.Property(e => e.MaintenaceRequest).HasColumnName("maintenace_request");
            entity.Property(e => e.MaintenaceRequestStatus).HasColumnName("maintenace_request_status");
            entity.Property(e => e.Notification).HasColumnName("notification");

            entity.HasOne(e => e.House)
                .WithMany(h => h.Bookings)
                .HasForeignKey(e => e.HouseId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Tenant)
                .WithMany(u => u.TenantBookings)
                .HasForeignKey(e => e.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Owner)
                .WithMany(u => u.OwnerBookings)
                .HasForeignKey(e => e.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}