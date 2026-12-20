using RY.Merchants.Domain;

namespace RY.Merchants.Application;

internal sealed partial class MerchantService
{
    public async Task<BranchView[]> Branches(Guid? merchantId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "branches.read", false, ct);
        var operational = await OperationalRules.IsOperational(store, s.Merchant, Today, ct);
        return (await store.ResourcesAsync<Branch>(s.Id, ct)).Where(x => s.AllowsBranch(x.Id)).Select(x => BranchView.From(x, operational)).ToArray();
    }

    public async Task<BranchView> BranchDetails(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "branches.read", false, ct);
        return BranchView.From(await OwnedBranch(s, id, ct), await OperationalRules.IsOperational(store, s.Merchant, Today, ct));
    }

    public async Task<BranchView> SaveBranch(Guid? merchantId, Guid? id, BranchInput input, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "branches.manage", true, ct);
        if (id is null) Rules.Require(s.AllBranches, "merchant.forbidden", 403);
        var branch = id is Guid branchId ? await OwnedBranch(s, branchId, ct) : null;
        if (branch is not null) Rules.Version(input.Version, branch.Version);
        var previousMain = branch?.IsMainBranch ?? false;
        Rules.Require(s.AllBranches || previousMain == input.IsMainBranch, "merchant.forbidden", 403);
        var type = Rules.EnumValue<BranchType>(input.BranchType, "branch_type");
        var code = Rules.Code(input.BranchCode, "branch_code");
        var info = new BranchInformation(code, Rules.Text(input.BranchName, 160, "branch_name"), type,
            Rules.Optional(input.ManagerName, 120, "manager_name"), Rules.Mobile(input.Mobile), Rules.Optional(input.Phone, 32, "phone"),
            type == BranchType.Physical ? Rules.Text(input.Province, 80, "province") : Rules.Optional(input.Province, 80, "province"),
            type == BranchType.Physical ? Rules.Text(input.City, 80, "city") : Rules.Optional(input.City, 80, "city"),
            type == BranchType.Physical ? Rules.Text(input.Address, 500, "address") : Rules.Optional(input.Address, 500, "address"), Rules.PostalCode(input.PostalCode));
        var branches = await store.ResourcesAsync<Branch>(s.Id, ct);
        Rules.State(!branches.Any(x => x.Id != id && x.Information.BranchCode == code), "merchant.duplicate_branch_code");
        var existingMain = branches.SingleOrDefault(x => x.IsMainBranch && x.Id != id);
        if ((s.Merchant.Status is MerchantStatus.Active or MerchantStatus.Suspended) && s.Merchant.RequiresMainBranch)
        {
            if (previousMain) Rules.State(input.IsMainBranch && type == BranchType.Physical, "merchant.main_branch_required");
            if (input.IsMainBranch) Rules.State(branch?.Status == ResourceStatus.Active && type == BranchType.Physical, "merchant.main_branch_required");
        }
        if (input.IsMainBranch && existingMain is not null)
        {
            // Release the partial unique index before claiming it in this same transaction.
            existingMain.Edit(existingMain.Information, false, Now);
            await store.SaveAsync(ct);
        }
        if (branch is null)
        {
            branch = new(s.Id, info, input.IsMainBranch, Now);
            store.Add(branch);
        }
        else branch.Edit(info, input.IsMainBranch, Now);
        await Write("branch_saved", "merchant_branch", branch.Id, ct);
        return BranchView.From(branch, await OperationalRules.IsOperational(store, s.Merchant, Today, ct));
    }

    public async Task<BranchView> ChangeBranch(Guid? merchantId, Guid id, bool activate, Decision decision, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "branches.manage", true, ct);
        var branch = await OwnedBranch(s, id, ct);
        Rules.Version(decision.Version, branch.Version);
        Rules.State(activate || !branch.IsMainBranch || !s.Merchant.RequiresMainBranch || s.Merchant.Status is not (MerchantStatus.Active or MerchantStatus.Suspended),
            "merchant.main_branch_required");
        branch.SetStatus(activate ? ResourceStatus.Active : ResourceStatus.Suspended, Now);
        await Write(activate ? "branch_activated" : "branch_suspended", "merchant_branch", id, ct);
        return BranchView.From(branch, await OperationalRules.IsOperational(store, s.Merchant, Today, ct));
    }

    public async Task<TerminalView[]> Terminals(Guid? merchantId, Guid? branchId, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "terminals.read", false, ct);
        if (branchId is Guid filter) _ = await OwnedBranch(s, filter, ct);
        var branches = (await store.ResourcesAsync<Branch>(s.Id, ct)).Where(b => s.AllowsBranch(b.Id)).ToDictionary(b => b.Id);
        var operational = await OperationalRules.IsOperational(store, s.Merchant, Today, ct);
        return (await store.ResourcesAsync<Terminal>(s.Id, ct)).Where(x => (branchId is null || x.BranchId == branchId) && branches.ContainsKey(x.BranchId))
            .Select(x => TerminalView.From(x, branches[x.BranchId], operational)).ToArray();
    }

    public async Task<TerminalView> TerminalDetails(Guid? merchantId, Guid id, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "terminals.read", false, ct);
        var terminal = await Owned<Terminal>(s, id, ct);
        var branch = await OwnedBranch(s, terminal.BranchId, ct);
        return TerminalView.From(terminal, branch, await OperationalRules.IsOperational(store, s.Merchant, Today, ct));
    }

    public async Task<TerminalView> SaveTerminal(Guid? merchantId, Guid? id, TerminalInput input, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "terminals.manage", true, ct);
        var terminal = id is Guid existing ? await Owned<Terminal>(s, existing, ct) : null;
        if (terminal is not null && !s.AllowsBranch(terminal.BranchId)) throw Missing();
        var branch = await OwnedBranch(s, input.BranchId, ct);
        var type = Rules.EnumValue<TerminalType>(input.TerminalType, "terminal_type");
        var name = Rules.Text(input.TerminalName, 160, "terminal_name");
        var origins = Rules.Origins(input.AllowedOrigins);
        Rules.Require(origins.Length == 0 || type is TerminalType.OnlineGateway or TerminalType.API, "merchant.invalid_allowed_origins");
        Rules.Require(type != TerminalType.PhysicalPOS || branch.Information.BranchType == BranchType.Physical, "merchant.invalid_terminal_branch");
        if (terminal is null)
        {
            terminal = new(s.Id, await store.NextNumberAsync("terminal", ct), branch.Id, name, type, origins, Now);
            store.Add(terminal);
        }
        else
        {
            Rules.Version(input.Version, terminal.Version);
            terminal.Edit(branch.Id, name, type, origins, Now);
        }
        await Write("terminal_saved", "merchant_terminal", terminal.Id, ct);
        return TerminalView.From(terminal, branch, await OperationalRules.IsOperational(store, s.Merchant, Today, ct));
    }

    public async Task<TerminalView> ChangeTerminal(Guid? merchantId, Guid id, bool activate, Decision decision, CancellationToken ct)
    {
        var s = await Resolve(merchantId, "terminals.manage", true, ct);
        var terminal = await Owned<Terminal>(s, id, ct);
        var branch = await OwnedBranch(s, terminal.BranchId, ct);
        Rules.Version(decision.Version, terminal.Version);
        var operational = await OperationalRules.IsOperational(store, s.Merchant, Today, ct);
        terminal.SetStatus(activate ? ResourceStatus.Active : ResourceStatus.Suspended, branch, operational, Now);
        await Write(activate ? "terminal_activated" : "terminal_suspended", "merchant_terminal", id, ct);
        return TerminalView.From(terminal, branch, operational);
    }
}
