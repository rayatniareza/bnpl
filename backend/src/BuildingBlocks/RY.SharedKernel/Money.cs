namespace RY.SharedKernel;

/// <summary>Signed integer Rials. Currency is validated at construction, never converted implicitly.</summary>
public readonly record struct Money
{
    public long AmountRial { get; }
    public string Currency => "IRR";

    public Money(long amountRial, string currency = "IRR")
    {
        if (currency != Currency)
            throw new ArgumentException("Only IRR is supported.", nameof(currency));
        AmountRial = amountRial;
    }

    public static Money operator +(Money left, Money right) => new(checked(left.AmountRial + right.AmountRial));
    public static Money operator -(Money left, Money right) => new(checked(left.AmountRial - right.AmountRial));

    public decimal ToToman() => AmountRial / 10m;

    public static Money FromToman(decimal toman)
    {
        var rial = toman * 10m;
        if (rial != decimal.Truncate(rial))
            throw new ArgumentException("Fractional Rials require an explicit rounding policy.", nameof(toman));
        return new Money(checked((long)rial));
    }
}
