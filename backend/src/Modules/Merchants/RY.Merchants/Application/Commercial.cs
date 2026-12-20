using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal sealed partial class MerchantService
{
    public async Task<AgreementView[]> Agreements(Guid? merchantId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "contracts.read", false, ct);
        return (await store.ResourcesAsync<Agreement>(s.Id, ct)).Where(x => actor.IsAdmin || x.ApprovedAt is not null).Select(AgreementView.From).ToArray();
    }

    public async Task<AgreementView> AgreementDetails(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "contracts.read", false, ct);
        var agreement = await Owned<Agreement>(s, id, ct);
        return actor.IsAdmin || agreement.ApprovedAt is not null ? AgreementView.From(agreement) : throw Missing();
    }

    public async Task<AgreementView> SaveAgreement(Guid merchantId, Guid? id, ContractInput input, bool replace, CancellationToken ct)
    {
        AdminOnly(actor);
        var s = await Resolve(merchantId, "", true, ct);
        var current = id is Guid existing ? await Owned<Agreement>(s, existing, ct) : null;
        if (current is not null) Rules.Version(input.Version, current.Version);
        if (replace) Rules.State(current?.ApprovedAt is not null, "merchant.contract_replacement_requires_approval");
        var dates = new AgreementDates(input.EffectiveFrom, input.EffectiveTo);
        var commission = (input.CommissionPolicy ?? throw new MerchantRule("merchant.invalid_commission")).ToDomain();
        var settlement = (input.SettlementPolicy ?? throw new MerchantRule("merchant.invalid_settlement")).ToDomain();
        if (input.SignedDocumentId is Guid document)
            Rules.Require((await Owned<MerchantDocument>(s, document, ct)).DocumentType == DocumentType.MerchantAgreement, "merchant.invalid_agreement_document");
        if (settlement.SettlementAccountId is Guid account) _ = await Owned<BankAccount>(s, account, ct);
        if (replace || current is null)
        {
            var number = current?.ContractNumber ?? await store.NextNumberAsync("contract", ct);
            var version = 1;
            if (current is not null)
            {
                var latest = (await store.ResourcesAsync<Agreement>(s.Id, ct)).Where(x => x.ContractNumber == number).MaxBy(x => x.ContractVersion);
                Rules.State(latest?.Id == current.Id, "merchant.contract_version_exists");
                version = checked(current.ContractVersion + 1);
            }
            current = new(s.Id, number, version, dates, commission, settlement, input.SignedDocumentId, current?.Id, Now);
            store.Add(current);
        }
        else current.Edit(dates, commission, settlement, input.SignedDocumentId, Now);
        await Write(replace ? "contract_replacement_created" : "contract_terms_saved", "merchant_contract", current.Id, ct);
        return AgreementView.From(current);
    }

    public async Task<AgreementView> ChangeAgreement(Guid merchantId, Guid id, string action, Decision decision, CancellationToken ct)
    {
        AdminOnly(actor);
        var s = await Resolve(merchantId, "", true, ct);
        var agreement = await Owned<Agreement>(s, id, ct);
        Rules.Version(decision.Version, agreement.Version);
        var reason = action is "suspend" or "terminate" or "return-to-draft";
        if (reason) _ = Rules.Reason(decision.Reason);
        switch (action)
        {
            case "submit": agreement.Submit(Now); break;
            case "return-to-draft": agreement.ReturnToDraft(Now); break;
            case "approve":
                Rules.State(agreement.SignedDocumentId is not null, "merchant.contract_not_ready");
                var document = await Owned<MerchantDocument>(s, agreement.SignedDocumentId!.Value, ct);
                Rules.State(document.DocumentType == DocumentType.MerchantAgreement && document.ReviewStatus == Verification.Approved, "merchant.agreement_document_not_approved");
                if (agreement.SettlementPolicy.SettlementAccountId is Guid account)
                    Rules.State((await Owned<BankAccount>(s, account, ct)).VerificationStatus == Verification.Approved, "merchant.account_not_approved");
                agreement.Approve(actor.IdentityId, Now);
                break;
            case "activate": agreement.Activate(Today, await store.ResourcesAsync<Agreement>(s.Id, ct), Now); break;
            case "suspend": agreement.End(ContractStatus.Suspended, Today, Now); break;
            case "expire": agreement.End(ContractStatus.Expired, Today, Now); break;
            case "terminate": agreement.End(ContractStatus.Terminated, Today, Now); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
        await Write("contract_" + action.Replace('-', '_'), "merchant_contract", id, ct, reason);
        return AgreementView.From(agreement);
    }

    public async Task<BankView[]> Accounts(Guid? merchantId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "accounts.read", false, ct);
        return (await store.ResourcesAsync<BankAccount>(s.Id, ct)).Select(x => BankView.From(x, s.Merchant.PrimaryBankAccountId)).ToArray();
    }

    public async Task<BankView> AccountDetails(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "accounts.read", false, ct);
        return BankView.From(await Owned<BankAccount>(s, id, ct), s.Merchant.PrimaryBankAccountId);
    }

    public async Task<BankView> RequestAccount(Guid? merchantId, BankInput input, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "accounts.request_change", true, ct);
        var reasonRequired = s.Merchant.PrimaryBankAccountId is not null;
        if (reasonRequired) _ = Rules.Reason(input.Reason);
        var iban = Rules.Iban(input.Iban);
        Rules.State(!(await store.ResourcesAsync<BankAccount>(s.Id, ct)).Any(x => x.Iban == iban), "merchant.duplicate_iban");
        var account = new BankAccount(s.Id, Rules.Text(input.AccountHolderName, 160, "account_holder_name"), Rules.Text(input.BankName, 120, "bank_name"),
            iban, Rules.Optional(input.AccountNumber, 40, "account_number"), input.IsPrimary, actor.IdentityId, Now);
        store.Add(account);
        await Write("account_requested", "merchant_bank_account", account.Id, ct, reasonRequired);
        return BankView.From(account, s.Merchant.PrimaryBankAccountId);
    }

    public async Task<BankView> ReviewAccount(Guid merchantId, Guid id, string action, Decision decision, CancellationToken ct)
    {
        AdminOnly(actor);
        RequireDevelopmentReview();
        var s = await Resolve(merchantId, "", true, ct);
        var account = await Owned<BankAccount>(s, id, ct);
        Rules.Version(decision.Version, account.Version);
        var reason = action != "approve" || (account.RequestedPrimary && s.Merchant.PrimaryBankAccountId is not null);
        if (reason) _ = Rules.Reason(decision.Reason);
        switch (action)
        {
            case "approve":
                account.Review(true, actor.IdentityId, Now);
                if (account.RequestedPrimary || s.Merchant.PrimaryBankAccountId is null) s.Merchant.SetPrimary(account, Now);
                break;
            case "reject": account.Review(false, actor.IdentityId, Now); break;
            case "make-primary": s.Merchant.SetPrimary(account, Now); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
        await Write("account_" + action.Replace('-', '_'), "merchant_bank_account", id, ct, reason);
        return BankView.From(account, s.Merchant.PrimaryBankAccountId);
    }
}
