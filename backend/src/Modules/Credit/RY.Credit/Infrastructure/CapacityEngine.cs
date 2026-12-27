using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Transactions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RY.Audit.Contracts;
using RY.Credit.Application;
using RY.Credit.Contracts;
using RY.Credit.Domain;
using RY.Customers.Contracts;
using RY.Merchants.Contracts;
using RY.Organizations.Contracts;
using RY.Products.Contracts;

namespace RY.Credit.Infrastructure;

internal sealed partial class CapacityEngine(CreditDbContext db, TimeProvider clock, IAuditWriter audit,
    IHttpContextAccessor http, IHostEnvironment environment, IConfiguration settings, ICustomerCreditLookup customers,
    IOrganizationQueries organizations, IMerchantQueries merchants, IProductCatalogQuery catalog,
    IProductEligibilityService eligibility, ICreditPaymentVerification payments, ICreditRestorationVerification restorations)
    : ICreditActivation, ICreditFacilityQuery, ICreditAvailabilityService, ICreditReservationService,
      ICreditCaptureService, ICreditRestorationService, ICreditExposureQuery, ICreditIntegrityService,
      ICreditReconciliationQuery, ICapacityOperations
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    private DateTimeOffset Now { get { var now = clock.GetUtcNow(); return now.AddTicks(-(now.Ticks % 10)); } }
    private static DateOnly BusinessDate(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Tehran).DateTime);
    private static string Rial(long amount) => amount.ToString(CultureInfo.InvariantCulture);
    private static CreditOperationException Error(string code, int status = 409) => new("credit." + code, status);
    private static CreditOperationException Missing() => Error("not_found", 404);
    private static CreditOperationException Invalid() => Error("invalid_command", 400);

    private void MutationAllowed(bool trusted = false)
    {
        if (!environment.IsDevelopment() || (trusted && http.HttpContext is not null))
            throw Error("command_forbidden", 403);
    }

    private static string Token(string? value)
    {
        if (value is not { Length: > 0 and <= 128 } || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or ':' or '-' or '_')))
            throw Invalid();
        return value;
    }

    private static async Task<T> Transaction<T>(Func<Task<T>> work)
    {
        if (TransactionCurrent()) return await work();
        using var tx = new TransactionScope(TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted, Timeout = TimeSpan.FromSeconds(60) },
            TransactionScopeAsyncFlowOption.Enabled);
        var result = await work();
        tx.Complete();
        return result;
    }

    private static bool TransactionCurrent() => System.Transactions.Transaction.Current is not null;

    private Task Lock(string key, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({"ry.credit.v1:" + key}, 0))", ct);

    private async Task LockScopes(CreditFacility f, CancellationToken ct)
    {
        await Lock($"customer:{f.CustomerId:N}", ct);
        if (f.OrganizationId is { } org) await Lock($"organization:{org:N}", ct);
        if (f.OrganizationProgramId is { } program) await Lock($"program:{program:N}", ct);
        if (f.OrganizationContractId is { } agreement) await Lock($"agreement:{agreement:N}", ct);
        await Lock($"facility:{f.Id:N}", ct);
    }

    private async Task<T> Operation<T>(string scope, string key, string? business, object command,
        Func<Task<T>> change, CancellationToken ct, string? auxiliaryReference = null) where T : class
    {
        Token(key);
        if (business is not null) Token(business);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command, command.GetType())));
        return await Transaction(async () =>
        {
            await Lock($"operation:{scope}:{key}", ct);
            var replay = await db.Operations.AsNoTracking().SingleOrDefaultAsync(x => x.Scope == scope && x.IdempotencyKey == key, ct);
            if (replay is not null)
            {
                if (replay.Fingerprint != fingerprint) throw Error("idempotency_conflict");
                return JsonSerializer.Deserialize<T>(replay.ResponseJson) ?? throw Error("inconsistent_operation");
            }
            if (business is not null)
            {
                await Lock($"reference:{scope}:{business}", ct);
                if (await db.Operations.AnyAsync(x => x.Scope == scope && x.BusinessReference == business, ct))
                    throw Error("duplicate_reference");
            }
            if (auxiliaryReference is not null) await Lock($"payment:{auxiliaryReference}", ct);
            var result = await change();
            db.Operations.Add(new CreditOperation { Scope = scope, IdempotencyKey = key, BusinessReference = business,
                Fingerprint = fingerprint, ResponseJson = JsonSerializer.Serialize(result), CreatedAtUtc = Now });
            await db.SaveChangesAsync(ct);
            return result;
        });
    }

    private async Task<CreditFacility> Facility(Guid id, Guid? owner, CancellationToken ct) =>
        await db.Facilities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && (owner == null || x.CustomerId == owner), ct) ?? throw Missing();

    private async Task<CreditFacility> MutableFacility(Guid id, CancellationToken ct)
    {
        var row = await db.Facilities.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        await db.Entry(row).ReloadAsync(ct);
        _ = row.Position.Available(row.IsRevolving);
        return row;
    }

    private async Task Move(CreditFacility f, Position next, string type, long amount, string source, string reference,
        string key, string reason, Guid? actor, DateTimeOffset at, CancellationToken ct)
    {
        var before = f.Position;
        f.Apply(next, at);
        db.Movements.Add(new CreditMovement
        {
            Id = Guid.NewGuid(), FacilityId = f.Id, SequenceNumber = f.ConcurrencyVersion, MovementType = type, AmountRial = amount,
            SourceModule = source, SourceReferenceId = reference, IdempotencyKey = key, ReasonCode = reason, ActorId = actor,
            CreatedAtUtc = at, CorrelationId = http.HttpContext?.TraceIdentifier is { Length: <= 128 } correlation ? correlation : null,
            PreviousLimitRial = before.Limit, PreviousUtilizedRial = before.Utilized, PreviousReservedRial = before.Reserved,
            PreviousBlockedRial = before.Blocked, PreviousConsumedRial = before.Consumed, PreviousStatus = before.Status,
            NewLimitRial = next.Limit, NewUtilizedRial = next.Utilized, NewReservedRial = next.Reserved,
            NewBlockedRial = next.Blocked, NewConsumedRial = next.Consumed, NewStatus = next.Status
        });
        await audit.WriteAsync("Credit", type, "CreditFacility", f.Id,
            reasonCode: source == "CreditOperations" ? type : reason, actorId: actor);
        ct.ThrowIfCancellationRequested();
    }

    private static string FacilityType(CreditFacility f) => f.OrganizationId is null ? "Individual" : "Corporate";
    private static FacilityView View(CreditFacility f, long spendable) => new(f.Id, f.FacilityNumber, f.CustomerId,
        f.SourceApplicationId, f.ProductVersionId, FacilityType(f), f.OrganizationId, f.EmployeeMembershipId, f.OrganizationProgramId,
        Rial(f.CreditLimitRial), Rial(f.UtilizedAmountRial), Rial(f.ReservedAmountRial), Rial(f.BlockedAmountRial), Rial(f.ConsumedAmountRial),
        Rial(f.Position.Available(f.IsRevolving)), Rial(spendable), f.Status.ToString(), f.IsRevolving, f.ActivatedAtUtc, f.ExpiresAtUtc, f.ConcurrencyVersion);
    private static ReservationView View(CreditReservation r) => new(r.Id, r.ReservationNumber, r.FacilityId, r.CustomerId,
        r.MerchantId, r.TerminalId, r.SourceReferenceId, r.ProductVersionId, Rial(r.PurchaseAmountRial), Rial(r.ReservedPrincipalRial),
        Rial(r.ImmediatePaymentRial), r.Status.ToString(), r.CreatedAtUtc, r.ExpiresAtUtc, r.CapturedAtUtc, r.ReleasedAtUtc,
        r.DrawId, r.CaptureReference, r.ConcurrencyVersion);
    private static DrawView View(CreditDraw d) => new(d.Id, d.ReservationId, d.FacilityId, d.CustomerId,
        Rial(d.CapturedPrincipalRial), Rial(d.RemainingPrincipalRial), d.CaptureReference);
}
