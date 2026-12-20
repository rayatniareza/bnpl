using Microsoft.EntityFrameworkCore;
using RY.Audit.Application;
using RY.Audit.Domain;

namespace RY.Audit.Infrastructure;

internal sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options), IAuditStore
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(AuditModule.Schema);
        var events = builder.Entity<AuditEvent>();
        events.ToTable("events");
        events.Property(e => e.Id).ValueGeneratedNever();
        events.HasIndex(e => new { e.OccurredAt, e.Id });
        events.HasIndex(e => new { e.ActorId, e.OccurredAt });
        events.HasIndex(e => new { e.TargetId, e.OccurredAt });
        events.HasIndex(e => e.CorrelationId);
        events.HasIndex(e => new { e.Module, e.Action });
    }

    private void EnsureAppendOnly()
    {
        if (ChangeTracker.Entries<AuditEvent>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Audit events are append-only.");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public Task InitializeAsync(CancellationToken token) => Database.MigrateAsync(token);

    public async Task AppendAsync(AuditEvent entry, CancellationToken token)
    {
        Add(entry);
        await SaveChangesAsync(token);
    }

    public Task<AuditEvent?> FindAsync(Guid id, CancellationToken token) =>
        Set<AuditEvent>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, token);

    public async Task<(List<AuditEvent>, int)> SearchAsync(AuditQuery query, CancellationToken token)
    {
        var rows = Filter(Set<AuditEvent>().AsNoTracking(), query);
        var total = await rows.CountAsync(token);
        var items = await Order(rows, query).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(token);
        return (items, total);
    }

    internal static IQueryable<AuditEvent> Filter(IQueryable<AuditEvent> rows, AuditQuery q)
    {
        if (q.From?.ToUniversalTime() is { } fromUtc) rows = rows.Where(e => e.OccurredAt >= fromUtc);
        if (q.To?.ToUniversalTime() is { } toUtc) rows = rows.Where(e => e.OccurredAt < toUtc);
        if (q.ActorId.HasValue) rows = rows.Where(e => e.ActorId == q.ActorId);
        if (q.TargetId.HasValue) rows = rows.Where(e => e.TargetId == q.TargetId);
        if (q.CorrelationId.HasValue) rows = rows.Where(e => e.CorrelationId == q.CorrelationId);
        if (!string.IsNullOrEmpty(q.Module)) rows = rows.Where(e => e.Module == q.Module);
        if (!string.IsNullOrEmpty(q.Action)) rows = rows.Where(e => e.Action == q.Action);
        if (!string.IsNullOrEmpty(q.ActorType)) rows = rows.Where(e => e.ActorType == q.ActorType);
        if (!string.IsNullOrEmpty(q.TargetType)) rows = rows.Where(e => e.TargetType == q.TargetType);
        if (!string.IsNullOrEmpty(q.Outcome)) rows = rows.Where(e => e.Outcome == q.Outcome);
        if (Guid.TryParse(q.Search, out var id))
            rows = rows.Where(e => e.Id == id || e.TargetId == id || e.ActorId == id || e.CorrelationId == id);
        else if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLowerInvariant();
            rows = rows.Where(e => e.Module.ToLower().Contains(term) || e.Action.ToLower().Contains(term) ||
                e.ActorType.ToLower().Contains(term) || e.TargetType.ToLower().Contains(term) || e.Outcome.ToLower().Contains(term));
        }
        return rows;
    }

    internal static IOrderedQueryable<AuditEvent> Order(IQueryable<AuditEvent> rows, AuditQuery q)
    {
        var asc = q.Direction == "asc";
        var sorted = q.Sort switch
        {
            "module" => asc ? rows.OrderBy(e => e.Module) : rows.OrderByDescending(e => e.Module),
            "action" => asc ? rows.OrderBy(e => e.Action) : rows.OrderByDescending(e => e.Action),
            "outcome" => asc ? rows.OrderBy(e => e.Outcome) : rows.OrderByDescending(e => e.Outcome),
            _ => asc ? rows.OrderBy(e => e.OccurredAt) : rows.OrderByDescending(e => e.OccurredAt)
        };
        return asc ? sorted.ThenBy(e => e.Id) : sorted.ThenByDescending(e => e.Id);
    }
}
