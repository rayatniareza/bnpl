namespace RY.Crm.Domain;

internal sealed class TicketCategory
{
    private TicketCategory() { }

    public TicketCategory(string code, string label, int sortOrder = 0)
    {
        Id = Guid.NewGuid();
        Code = TicketText.CategoryCode(code);
        Update(label, true, sortOrder);
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string Label { get; private set; } = null!;
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public int Version { get; private set; }

    public void Update(string label, bool isActive, int sortOrder)
    {
        var normalized = TicketText.CategoryLabel(label);
        if (sortOrder < 0)
            throw new TicketRuleException("invalid_category_sort_order");
        Version = checked(Version + 1);
        Label = normalized;
        IsActive = isActive;
        SortOrder = sortOrder;
    }
}
