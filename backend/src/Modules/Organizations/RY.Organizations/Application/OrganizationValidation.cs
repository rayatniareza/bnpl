using System.Globalization;
using RY.Organizations.Domain;

namespace RY.Organizations.Application;

internal sealed class OrganizationError(string code, int status, string? field = null) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
    public string? Field { get; } = field;
    public static OrganizationError Invalid(string field) => new("organization.invalid", 400, field);
    public static OrganizationError Missing() => new("organization.not_found", 404);
    public static OrganizationError Conflict(string code = "organization.invalid_state") => new(code, 409);
}

internal static class OrganizationValidation
{
    public static string? Text(string? value, int max, string field, bool required = false)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return required ? throw OrganizationError.Invalid(field) : null;
        if (value.Length > max || value.Any(char.IsControl)) throw OrganizationError.Invalid(field);
        return value.Normalize().Replace('\u064a', '\u06cc').Replace('\u0643', '\u06a9');
    }

    public static string Digits(string value) => new(value.Select(c => c switch
    {
        >= '\u06f0' and <= '\u06f9' => (char)('0' + c - '\u06f0'),
        >= '\u0660' and <= '\u0669' => (char)('0' + c - '\u0660'), _ => c
    }).ToArray());

    private static string? Number(string? value, int length, string field, bool required = false)
    {
        if (Text(value, length, field, required) is not { } text) return null;
        text = Digits(text);
        return text.Length == length && text.All(char.IsAsciiDigit) ? text : throw OrganizationError.Invalid(field);
    }

    private static string? Mobile(string? value, string field, bool required = false)
    {
        if (Text(value, 40, field, required) is not { } text) return null;
        text = Digits(string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '(' and not ')')));
        if (text.StartsWith("0098", StringComparison.Ordinal)) text = "+" + text[2..];
        else if (text.StartsWith("98", StringComparison.Ordinal)) text = "+" + text;
        else if (text.StartsWith("09", StringComparison.Ordinal)) text = "+98" + text[1..];
        return text.Length == 13 && text.StartsWith("+989", StringComparison.Ordinal) && text[1..].All(char.IsAsciiDigit)
            ? text : throw OrganizationError.Invalid(field);
    }

    private static string? NationalId(string? value)
    {
        if (Number(value, 10, "nationalId") is not { } id) return null;
        var remainder = Enumerable.Range(0, 9).Sum(i => (id[i] - '0') * (10 - i)) % 11;
        if (id.All(x => x == id[0]) || id.AsSpan(3, 6).SequenceEqual("000000") || id[9] - '0' != (remainder < 2 ? remainder : 11 - remainder))
            throw OrganizationError.Invalid("nationalId");
        return id;
    }

    private static long Rial(string? text, string field) =>
        long.TryParse(Digits(text?.Trim() ?? ""), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value : throw OrganizationError.Invalid(field);

    private static T Option<T>(string? text, string field) where T : struct, Enum =>
        Enum.TryParse<T>(text, true, out var value) && Enum.IsDefined(value) &&
        string.Equals(value.ToString(), text, StringComparison.OrdinalIgnoreCase) ? value : throw OrganizationError.Invalid(field);

    public static OrganizationProfile Organization(OrganizationInput input) => new()
    {
        LegalName = Text(input.LegalName, 160, "legalName", true)!, DisplayName = Text(input.DisplayName, 160, "displayName", true)!,
        NationalIdentifier = Number(input.NationalIdentifier, 11, "nationalIdentifier", true)!,
        RegistrationNumber = Text(input.RegistrationNumber, 32, "registrationNumber"), EconomicCode = Text(input.EconomicCode, 32, "economicCode"),
        OrganizationType = Text(input.OrganizationType, 80, "organizationType"), Industry = Text(input.Industry, 100, "industry"),
        RepresentativeName = Text(input.RepresentativeName, 160, "representativeName"), RepresentativeMobile = Mobile(input.RepresentativeMobile, "representativeMobile"),
        ContactPhone = Text(input.ContactPhone, 32, "contactPhone"), Email = Text(input.Email, 254, "email"),
        Province = Text(input.Province, 80, "province"), City = Text(input.City, 80, "city"), Address = Text(input.Address, 500, "address"),
        PostalCode = Number(input.PostalCode, 10, "postalCode"), MerchantId = input.MerchantId == Guid.Empty ? throw OrganizationError.Invalid("merchantId") : input.MerchantId
    };

    public static AgreementTerms Agreement(ContractInput input)
    {
        var terms = new AgreementTerms
        {
            EffectiveFrom = input.EffectiveFrom, EffectiveTo = input.EffectiveTo, MaximumEmployees = input.MaximumEmployees,
            AggregateExposureCeilingRial = Rial(input.AggregateExposureCeilingRial, "aggregateExposureCeilingRial"),
            DefaultEmployeeCeilingRial = Rial(input.DefaultEmployeeCeilingRial, "defaultEmployeeCeilingRial"),
            GuaranteeType = Option<Guarantee>(input.GuaranteeType, "guaranteeType"),
            RepaymentResponsibility = Option<Responsibility>(input.RepaymentResponsibility, "repaymentResponsibility"),
            FundingResponsibility = Option<Funding>(input.FundingResponsibility, "fundingResponsibility"),
            ContractDocumentId = input.ContractDocumentId == Guid.Empty ? throw OrganizationError.Invalid("contractDocumentId") : input.ContractDocumentId
        };
        return terms.Valid ? terms : throw OrganizationError.Invalid("contractTerms");
    }

    public static ProgramTerms Program(ProgramInput input) => new()
    {
        ProgramCode = Digits(Text(input.ProgramCode, 32, "programCode", true)!).ToUpperInvariant(),
        ProgramName = Text(input.ProgramName, 160, "programName", true)!, Description = Text(input.Description, 500, "description"),
        DefaultEmployeeCeilingRial = Rial(input.DefaultEmployeeCeilingRial, "defaultEmployeeCeilingRial"),
        MaximumEmployeeCeilingRial = Rial(input.MaximumEmployeeCeilingRial, "maximumEmployeeCeilingRial"),
        AggregateProgramCeilingRial = Rial(input.AggregateProgramCeilingRial, "aggregateProgramCeilingRial"),
        EffectiveFrom = input.EffectiveFrom, EffectiveTo = input.EffectiveTo,
        EligibilityDescription = Text(input.EligibilityDescription, 500, "eligibilityDescription")
    };

    public static bool TryEmployee(EmployeeInput input, string? existingNationalId, out EmployeeProfile profile, out string field)
    {
        try
        {
            if (input.EmploymentStartDate is { } start && input.EmploymentEndDate is { } end && start > end)
                throw OrganizationError.Invalid("employmentEndDate");
            if (input.ProgramId == Guid.Empty) throw OrganizationError.Invalid("programId");
            profile = new EmployeeProfile
            {
                EmployeeNumber = Digits(Text(input.EmployeeNumber, 32, "employeeNumber", true)!).ToUpperInvariant(),
                FirstName = Text(input.FirstName, 80, "firstName", true)!, LastName = Text(input.LastName, 80, "lastName", true)!,
                Mobile = Mobile(input.Mobile, "mobile", true)!, NationalId = input.NationalId is null ? existingNationalId : NationalId(input.NationalId),
                Department = Text(input.Department, 100, "department"), Position = Text(input.Position, 100, "position"),
                EmploymentStartDate = input.EmploymentStartDate, EmploymentEndDate = input.EmploymentEndDate,
                ProgramId = input.ProgramId, ConfiguredCeilingRial = string.IsNullOrWhiteSpace(input.ConfiguredCeilingRial) ? null : Rial(input.ConfiguredCeilingRial, "configuredCeilingRial")
            };
            field = "";
            return true;
        }
        catch (OrganizationError ex) { profile = null!; field = ex.Field!; return false; }
    }
}
