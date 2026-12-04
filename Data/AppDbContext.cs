using FashionStore.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, int>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductSku> ProductSkus => Set<ProductSku>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ReviewPhoto> ReviewPhotos => Set<ReviewPhoto>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<VendorOrder> VendorOrders => Set<VendorOrder>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<ProcessedStripeEvent> ProcessedStripeEvents => Set<ProcessedStripeEvent>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<UserSecurityToken> UserSecurityTokens => Set<UserSecurityToken>();
    public DbSet<UserAddress> UserAddresses => Set<UserAddress>();
    public DbSet<RefundRequest> RefundRequests => Set<RefundRequest>();
    public DbSet<RefundPhoto> RefundPhotos => Set<RefundPhoto>();

    protected override void ConfigureConventions(ModelConfigurationBuilder cb)
    {
        cb.Properties<decimal>().HavePrecision(18, 2);
        cb.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30); // readable enum values in SQL
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // SQL Server rejects multiple cascade paths, so default every app FK to Restrict
        // (Identity's own FKs are untouched) and opt in to cascade only for parent->child compositions below.
        foreach (var fk in b.Model.GetEntityTypes()
                     .Where(e => e.ClrType.Namespace == typeof(Product).Namespace)
                     .SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        // ── Users / Vendors ──
        b.Entity<ApplicationUser>().HasOne(u => u.Vendor).WithOne(v => v.User)
            .HasForeignKey<Vendor>(v => v.UserId);
        b.Entity<Vendor>(e =>
        {
            e.HasIndex(v => v.UserId).IsUnique();     // one user -> at most one shop
            e.HasIndex(v => v.BrandName).IsUnique();
            e.HasOne(v => v.ReviewedByAdmin).WithMany().HasForeignKey(v => v.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ── Catalog ──
        b.Entity<Category>(e =>
        {
            e.Property(c => c.CategoryCode).HasMaxLength(20).IsUnicode(false);
            e.Property(c => c.SortOrder).HasDefaultValue(0);
            e.Property(c => c.CreatedAt).HasColumnType("datetime2").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(c => c.UpdatedAt).HasColumnType("datetime2");
            e.HasIndex(c => c.CategoryCode).IsUnique();
            e.HasData(
                new Category { Id = 1, Name = "Shirt", CategoryCode = "SHIRT", SortOrder = 1, CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), UpdatedAt = null },
                new Category { Id = 2, Name = "Pants", CategoryCode = "PANTS", SortOrder = 2, CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), UpdatedAt = null },
                new Category { Id = 3, Name = "Dress", CategoryCode = "DRESS", SortOrder = 3, CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), UpdatedAt = null });
        });

        b.Entity<Product>(e =>
        {
            e.HasIndex(p => p.VendorId);
            e.HasIndex(p => new { p.CategoryId, p.IsActive });
            e.Property(p => p.Price).HasPrecision(10, 2).HasDefaultValue(0m);
            e.Property(p => p.StockQty).HasDefaultValue(0);
            e.HasMany(p => p.Skus).WithOne(s => s.Product).HasForeignKey(s => s.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Reviews).WithOne(r => r.Product).HasForeignKey(r => r.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProductSku>(e =>
        {
            e.HasIndex(s => s.SkuCode).IsUnique();
            e.HasIndex(s => new { s.ProductId, s.Size, s.Color }).IsUnique();
            e.HasIndex(s => new { s.Size, s.Color, s.Price }); // supports the size/colour/price filters
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_ProductSkus_Stock", "[StockQuantity] >= 0"); // can never go negative
                t.HasCheckConstraint("CK_ProductSkus_Price", "[Price] >= 0");
                t.HasCheckConstraint("CK_ProductSkus_ReservedStock", "[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [StockQuantity]");
            });
        });

        b.Entity<Review>(e =>
        {
            e.HasIndex(r => new { r.ProductId, r.UserId }).IsUnique(); // one review per buyer per product
            e.ToTable(t => t.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));
            e.HasMany(r => r.Photos).WithOne(p => p.Review).HasForeignKey(p => p.ReviewId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Promotions ──
        b.Entity<Promotion>(e =>
        {
            e.HasIndex(p => p.Code).IsUnique();
            e.HasOne(p => p.Vendor).WithMany(v => v.Promotions).HasForeignKey(p => p.VendorId);
            e.HasOne(p => p.CreatedBy).WithMany().HasForeignKey(p => p.CreatedByUserId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Promotions_Scope",
                    "([Scope] = 'Platform' AND [VendorId] IS NULL) OR ([Scope] = 'Vendor' AND [VendorId] IS NOT NULL)");
                t.HasCheckConstraint("CK_Promotions_Value", "[DiscountValue] > 0");
            });
        });

        // ── Cart ──
        b.Entity<Cart>(e =>
        {
            e.HasIndex(c => c.UserId).IsUnique();
            e.HasOne(c => c.User).WithOne(u => u.Cart).HasForeignKey<Cart>(c => c.UserId);
            e.HasMany(c => c.Items).WithOne(i => i.Cart).HasForeignKey(i => i.CartId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CartItem>(e =>
        {
            e.HasIndex(i => new { i.CartId, i.SkuId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_CartItems_Qty", "[Quantity] > 0"));
        });

        // ── Orders ──
        b.Entity<Order>(e =>
        {
            e.HasIndex(o => o.OrderNumber).IsUnique();
            e.HasIndex(o => new { o.BuyerId, o.CreatedAt });
            e.HasIndex(o => new { o.Status, o.ReservationExpiresAt });
            e.HasOne(o => o.Buyer).WithMany(u => u.Orders).HasForeignKey(o => o.BuyerId);
            e.HasOne(o => o.PlatformPromotion).WithMany().HasForeignKey(o => o.PlatformPromotionId);
            e.HasMany(o => o.VendorOrders).WithOne(v => v.Order).HasForeignKey(v => v.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(o => o.Payments).WithOne(p => p.Order).HasForeignKey(p => p.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(o => o.InstallmentPlan).WithOne(p => p.Order).HasForeignKey<InstallmentPlan>(p => p.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<VendorOrder>(e =>
        {
            e.HasIndex(v => new { v.VendorId, v.Status });
            e.HasOne(v => v.Vendor).WithMany(x => x.VendorOrders).HasForeignKey(v => v.VendorId);
            e.HasOne(v => v.VendorPromotion).WithMany().HasForeignKey(v => v.VendorPromotionId);
            e.HasMany(v => v.Items).WithOne(i => i.VendorOrder).HasForeignKey(i => i.VendorOrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OrderItem>(e =>
            e.ToTable(t => t.HasCheckConstraint("CK_OrderItems_Qty", "[Quantity] > 0")));

        b.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.StripeCheckoutSessionId).IsUnique()
                .HasFilter("[StripeCheckoutSessionId] IS NOT NULL");
            e.HasIndex(p => p.ReceiptNumber).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
            e.HasIndex(p => p.InstallmentId);
            e.HasOne(p => p.Installment).WithMany(i => i.Payments).HasForeignKey(p => p.InstallmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<InstallmentPlan>(e =>
        {
            e.HasIndex(p => p.OrderId).IsUnique();
            e.HasIndex(p => p.Status);
            e.HasMany(p => p.Installments).WithOne(i => i.InstallmentPlan).HasForeignKey(i => i.InstallmentPlanId)
                .OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("CK_InstallmentPlans_Count", "[InstallmentCount] > 0"));
        });

        b.Entity<Installment>(e =>
        {
            e.HasIndex(i => new { i.InstallmentPlanId, i.InstallmentNumber }).IsUnique();
            e.HasIndex(i => new { i.Status, i.DueDate });
            e.ToTable(t => t.HasCheckConstraint("CK_Installments_Amount", "[Amount] > 0"));
        });

        b.Entity<ActivityLog>(e =>
        {
            e.HasIndex(a => a.CreatedAt);
            e.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId);
        });

        // ── Security Tokens (MFA, OTP, Device Trust, Password Reset) ──
        b.Entity<UserSecurityToken>(e =>
        {
            e.HasIndex(t => t.UserId);
            e.HasIndex(t => t.TokenHash);
            e.HasIndex(t => new { t.UserId, t.TokenType, t.ExpiresAt, t.IsRevoked });
            e.HasOne(t => t.User).WithMany(u => u.SecurityTokens).HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── User Address Book ──
        b.Entity<UserAddress>(e =>
        {
            e.HasIndex(a => new { a.UserId, a.IsDefault });
            e.HasOne(a => a.User).WithMany(u => u.Addresses).HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Refunds ──
        b.Entity<RefundRequest>(e =>
        {
            e.HasIndex(r => r.VendorOrderId).IsUnique();   // one request per shop order
            e.HasIndex(r => r.Status);
            e.HasOne(r => r.VendorOrder).WithOne(v => v.RefundRequest).HasForeignKey<RefundRequest>(r => r.VendorOrderId);
            e.HasOne(r => r.Buyer).WithMany().HasForeignKey(r => r.BuyerId);
            e.HasOne(r => r.DecidedByAdmin).WithMany().HasForeignKey(r => r.DecidedByAdminId);
            e.HasMany(r => r.Photos).WithOne(p => p.RefundRequest).HasForeignKey(p => p.RefundRequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
