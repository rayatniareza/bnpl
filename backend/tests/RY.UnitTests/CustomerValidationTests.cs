using RY.Customers.Application;
using RY.Customers.Domain;

namespace RY.UnitTests;

public sealed class CustomerValidationTests
{
    private static readonly DateOnly Today = new(2025, 3, 21);
    private static readonly Profile Valid = new("علي", "آزمایشی", "۰۰۱۳۵۴۶۷۸۳", null, "۱۳۷۰/۰۱/۰۱",
        "user@example.invalid", "۱۲۳۴۵۶۷۸۹۰", "تهران", "تهران", "خیابان آزمایشی ۱", null);

    [Theory]
    [InlineData("0013546783")]
    [InlineData("۰۰۱۳۵۴۶۷۸۳")]
    [InlineData("٠٠١٣٥٤٦٧٨٣")]
    public void National_identifier_retains_leading_zeros(string id)
    {
        Assert.True(Iranian.NationalId(id));
        Assert.Equal("0013546783", Profile.Clean(id));
    }

    [Theory]
    [InlineData("0000000000")]
    [InlineData("9999999999")]
    [InlineData("0013546784")]
    [InlineData("001354678")]
    [InlineData("۰۰۱۳۵۴a۷۸۳")]
    [InlineData("00135467833")]
    public void Invalid_national_identifiers_are_rejected(string value) => Assert.False(Iranian.NationalId(value));

    [Fact]
    public void Normalization_preserves_half_spaces_and_legitimate_names()
    {
        Assert.Equal("کیان", Iranian.Normalize("  كيان "));
        Assert.True(Iranian.Name("علی‌رضا"));
        Assert.True(Iranian.Name("O’Connor"));
        Assert.False(Iranian.Name("-"));
        Assert.False(Iranian.Name("علی۴"));
    }

    [Fact]
    public void Jalali_conversion_handles_leap_days_and_business_date_boundary()
    {
        Assert.Equal(new DateOnly(1991, 3, 21), Iranian.Birth("۱۳۷۰/۰۱/۰۱", true, Today));
        Assert.Equal(new DateOnly(2021, 3, 20), Iranian.Birth("١٣٩٩-١٢-٣٠", true, Today));
        Assert.Null(Iranian.Birth("1400/12/30", true, Today));
        Assert.Null(Iranian.Birth("1404/01/02", true, Today));
        Assert.Null(Iranian.Birth("2025-03-22", false, Today));
        Assert.Null(Iranian.Birth("1402/13/01", true, Today));
        Assert.Null(Iranian.Birth("0000/00/00", true, Today));
        Assert.Equal(Today, Iranian.Birth("2025-03-21", false, Today));
        Assert.Equal(Today, BusinessDate.Today(BusinessDate.Midnight(Today)));
        Assert.Equal(Today.AddDays(-1), BusinessDate.Today(BusinessDate.Midnight(Today).AddSeconds(-1)));
    }

    [Fact]
    public void Each_provided_field_is_validated_even_in_a_partial_draft()
    {
        var check = new ProfileValidator(Today);
        Assert.True(check.Validate(Valid).IsValid);
        Assert.True(check.Validate(Valid with { NationalId = null, BirthDateJalali = null, FirstName = null }).IsValid);
        Assert.False(check.Validate(Valid with { BirthDate = "1991-03-21" }).IsValid);
        Assert.False(check.Validate(Valid with { Email = "not-an-email" }).IsValid);
        Assert.False(check.Validate(Valid with { PostalCode = "123456789" }).IsValid);
        Assert.False(check.Validate(Valid with { Address = "street\0address" }).IsValid);
        Assert.False(check.Validate(Valid with { City = new string('a', 81) }).IsValid);
    }

    [Fact]
    public void List_limits_and_sort_keys_are_allowlisted()
    {
        Assert.True(new Filters().Valid());
        Assert.False(new Filters { Page = 0 }.Valid());
        Assert.False(new Filters { PageSize = 101 }.Valid());
        Assert.False(new Filters { Direction = "up" }.Valid());
        Assert.False(new Filters { Sort = "mobile" }.Valid());
        Assert.False(new Filters { Status = "1" }.Valid());
        Assert.False(new Filters { From = Today, To = Today.AddDays(-1) }.Valid());
        Assert.True(new Filters { Status = "UnderReview", Sort = "submittedAt" }.Valid(queue: true));
    }
}
