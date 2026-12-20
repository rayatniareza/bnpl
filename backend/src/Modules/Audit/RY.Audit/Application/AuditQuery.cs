using FluentValidation;

namespace RY.Audit.Application;

internal sealed record AuditQuery(int Page = 1, int PageSize = 20, string Sort = "occurredAt",
    string Direction = "desc", string? Search = null, string? Module = null, string? Action = null,
    string? ActorType = null, Guid? ActorId = null, string? TargetType = null, Guid? TargetId = null,
    string? Outcome = null, Guid? CorrelationId = null, DateTimeOffset? From = null, DateTimeOffset? To = null);

internal sealed class AuditQueryValidator : AbstractValidator<AuditQuery>
{
    public AuditQueryValidator()
    {
        RuleFor(q => q.Page).InclusiveBetween(1, 1000000);
        RuleFor(q => q.PageSize).InclusiveBetween(1, 100);
        RuleFor(q => q.Direction).Must(d => d is "asc" or "desc");
        RuleFor(q => q.Sort).Must(s => s is "occurredAt" or "action" or "module" or "outcome");
        RuleFor(q => q.Search).MaximumLength(96);
        RuleFor(q => q.Module).MaximumLength(96);
        RuleFor(q => q.Action).MaximumLength(96);
        RuleFor(q => q.ActorType).MaximumLength(96);
        RuleFor(q => q.TargetType).MaximumLength(96);
        RuleFor(q => q.Outcome).MaximumLength(96);
        RuleFor(q => q.To).GreaterThan(q => q.From).When(q => q.From.HasValue && q.To.HasValue);
    }
}
