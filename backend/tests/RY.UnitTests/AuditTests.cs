using Microsoft.EntityFrameworkCore;
using RY.Audit.Application;
using RY.Audit.Domain;
using RY.Audit.Infrastructure;
using RY.Audit.Presentation;

namespace RY.UnitTests;

public class AuditTests
{
    private static AuditEvent Event(string? reason = "PolicyDenied", string method = "POST") =>
        AuditEvent.Create(DateTimeOffset.UnixEpoch, "Admin", Guid.NewGuid(), "Customers", "Kyc.Review",
            "Application", Guid.NewGuid(), "Failure", reason, Guid.NewGuid(), "0123456789abcdef0123456789abcdef", method);

    [Theory]
    [InlineData("123456")]
    [InlineData("mobile+989111111111")]
    [InlineData("a full reason")]
    [InlineData("Invalid\nValue")]
    public void Rejects_free_text_and_numeric_secrets_without_echoing_input(string value)
    {
        var error = Assert.Throws<ArgumentException>(() => Event(value));
        Assert.DoesNotContain(value, error.Message);
    }

    [Fact]
    public void Detail_restricts_trace_and_allowlists_metadata()
    {
        var entry = Event();
        var summary = AuditItem.From(entry, false);
        Assert.Null(summary.TraceId);
        Assert.Null(summary.SanitizedMetadata);
        Assert.Equal(entry.CorrelationId, summary.CorrelationId);
        var privileged = AuditItem.From(entry, true);
        Assert.Equal(entry.TraceId, privileged.TraceId);
        Assert.Equal("POST", privileged.SanitizedMetadata?.RequestMethod);
        Assert.Null(Event(method: "UNTRUSTED").RequestMethod);
    }

    [Fact]
    public async Task Context_refuses_edits_and_deletes_before_connecting()
    {
        await using var db = new AuditDbContext(new DbContextOptionsBuilder<AuditDbContext>().UseNpgsql().Options);
        var entry = Event();
        db.Update(entry);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.Remove(entry);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("append-only", error.Message);
    }

    [Fact]
    public void Query_bounds_page_and_rejects_unknown_sort_and_inverted_dates()
    {
        var validator = new AuditQueryValidator();
        Assert.True(validator.Validate(new AuditQuery()).IsValid);
        var invalid = new AuditQuery(Page: 0, PageSize: 101, Sort: "traceId", Direction: "any",
            From: DateTimeOffset.UnixEpoch, To: DateTimeOffset.UnixEpoch.AddDays(-1));
        Assert.Equal(5, validator.Validate(invalid).Errors.Count);
    }

    [Fact]
    public void Search_intersects_filters_and_resolves_timestamp_ties_by_id()
    {
        var first = Event();
        var second = Event();
        var rows = new[] { first, second }.AsQueryable();
        var q = new AuditQuery(Search: "kyC", ActorId: first.ActorId, From: first.OccurredAt);
        Assert.Same(first, Assert.Single(AuditDbContext.Filter(rows, q)));
        Assert.Empty(AuditDbContext.Filter(rows, q with { From = null, To = first.OccurredAt }));
        Assert.Same(second, Assert.Single(AuditDbContext.Filter(rows, new(Search: second.TargetId.ToString()))));
        Assert.Equal(rows.OrderByDescending(e => e.Id).ToArray(), AuditDbContext.Order(rows, new()).ToArray());
    }
}
