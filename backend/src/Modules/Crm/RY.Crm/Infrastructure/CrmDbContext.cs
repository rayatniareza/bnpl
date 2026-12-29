using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RY.Crm.Domain;

namespace RY.Crm.Infrastructure;

internal sealed class CrmDbContext(DbContextOptions<CrmDbContext> options) : DbContext(options)
{
    internal const string Schema = "crm";

    internal DbSet<Ticket> Tickets => Set<Ticket>();
    internal DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();
    internal DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    internal DbSet<TicketHistory> TicketHistories => Set<TicketHistory>();
    internal DbSet<TicketOperationReceipt> TicketOperationReceipts => Set<TicketOperationReceipt>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        var categories = builder.Entity<TicketCategory>().ToTable("ticket_categories");
        categories.HasKey(x => x.Code);
        categories.Property(x => x.Code).HasMaxLength(TicketText.CategoryCodeMax);
        categories.Property(x => x.Label).HasMaxLength(TicketText.CategoryLabelMax);
        categories.Property(x => x.Version).IsConcurrencyToken();
        categories.HasIndex(x => x.Id).IsUnique();
        categories.HasData(
            CategorySeed(1, "account", "حساب کاربری"),
            CategorySeed(2, "identity", "احراز هویت"),
            CategorySeed(3, "credit", "اعتبار خرید"),
            CategorySeed(4, "purchase", "خرید"),
            CategorySeed(5, "repayment", "اقساط و بازپرداخت"),
            CategorySeed(6, "refund", "بازگشت وجه"),
            CategorySeed(7, "technical", "مشکل فنی"),
            CategorySeed(8, "other", "سایر"),
            CategorySeed(9, "payment", "پرداخت"));

        var tickets = builder.Entity<Ticket>().ToTable("tickets");
        tickets.Property(x => x.Id).ValueGeneratedNever();
        tickets.Ignore(x => x.Reference);
        tickets.Property(x => x.ReferenceNumber).UseIdentityAlwaysColumn();
        tickets.HasIndex(x => x.ReferenceNumber).IsUnique();
        tickets.Property(x => x.Version).IsConcurrencyToken();
        tickets.Property(x => x.Subject).HasMaxLength(TicketText.SubjectMax);
        tickets.Property(x => x.CategoryCode).HasMaxLength(TicketText.CategoryCodeMax);
        tickets.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        tickets.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
        tickets.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
        tickets.Property(x => x.ResolutionCode).HasMaxLength(TicketText.ResolutionCodeMax);
        tickets.HasIndex(x => new { x.CustomerId, x.LastPublicActivityAt, x.Id });
        tickets.HasIndex(x => new { x.AssigneeId, x.UpdatedAt });
        tickets.HasIndex(x => new { x.CustomerId, x.CreatedAt, x.Id });
        tickets.HasIndex(x => new { x.Status, x.UpdatedAt, x.Id });
        tickets.HasIndex(x => new { x.CategoryCode, x.UpdatedAt, x.Id });
        tickets.HasOne<TicketCategory>().WithMany().HasForeignKey(x => x.CategoryCode).OnDelete(DeleteBehavior.Restrict);

        var messages = builder.Entity<TicketMessage>().ToTable("ticket_messages");
        messages.Property(x => x.Id).ValueGeneratedNever();
        messages.Property(x => x.Audience).HasConversion<string>().HasMaxLength(16);
        messages.Property(x => x.AuthorKind).HasConversion<string>().HasMaxLength(16);
        messages.Property(x => x.Body).HasMaxLength(TicketText.BodyMax);
        messages.HasIndex(x => new { x.TicketId, x.Version }).IsUnique();
        messages.HasIndex(x => new { x.TicketId, x.Audience, x.Version });
        tickets.HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
        tickets.Navigation(x => x.Messages).HasField("_messages").UsePropertyAccessMode(PropertyAccessMode.Field);

        var history = builder.Entity<TicketHistory>().ToTable("ticket_history");
        history.HasKey(x => new { x.TicketId, x.Version });
        history.Property(x => x.Kind).HasConversion<string>().HasMaxLength(24);
        history.Property(x => x.Reason).HasMaxLength(TicketText.ReasonMax);
        history.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(32);
        history.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(32);
        history.Property(x => x.FromPriority).HasConversion<string>().HasMaxLength(16);
        history.Property(x => x.ToPriority).HasConversion<string>().HasMaxLength(16);
        history.Property(x => x.FromCategoryCode).HasMaxLength(TicketText.CategoryCodeMax);
        history.Property(x => x.ToCategoryCode).HasMaxLength(TicketText.CategoryCodeMax);
        tickets.HasMany(x => x.History).WithOne().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
        tickets.Navigation(x => x.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);

        var receipts = builder.Entity<TicketOperationReceipt>().ToTable("ticket_operation_receipts", table =>
            table.HasCheckConstraint("ticket_operation_receipt_result",
                "result_version > 0 AND ((ticket_id IS NOT NULL AND category_code IS NULL AND category_id IS NULL) OR " +
                "(ticket_id IS NULL AND category_code IS NOT NULL AND category_id IS NOT NULL))"));
        receipts.HasKey(x => new { x.ActorId, x.OperationKey });
        receipts.Property(x => x.Command).HasMaxLength(TicketOperationReceipt.CommandMax);
        receipts.Property(x => x.PayloadFingerprint).HasMaxLength(TicketOperationReceipt.PayloadFingerprintMax);
        receipts.Property(x => x.CategoryCode).HasMaxLength(TicketText.CategoryCodeMax);
        receipts.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
        receipts.HasOne<TicketCategory>().WithMany().HasForeignKey(x => x.CategoryCode).OnDelete(DeleteBehavior.Restrict);

        foreach (var column in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            column.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(column.Name));
    }

    private static object CategorySeed(int order, string code, string label) => new
    {
        Id = new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)order),
        Code = code,
        Label = label,
        IsActive = true,
        SortOrder = order * 10,
        Version = 1
    };

    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);
}
