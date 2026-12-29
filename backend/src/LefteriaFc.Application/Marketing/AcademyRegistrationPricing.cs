using System.Text.Json;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.Marketing;

/// <summary>Whole-euro estimates for public intake. A single setting keeps each family
/// on one rate card even if configuration reloads while evidence is being rendered.
/// AcademyRegistration__PricingJson accepts one object with monthly (one to five
/// players in order), registration, kit and printing. Only an absent setting uses
/// the original terms. Invalid or incomplete overrides must never quote a fallback.</summary>
public sealed class AcademyRegistrationPricing
{
    private sealed record Rates(int[] Monthly, int Registration, int Kit, int Printing);
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    public static AcademyRegistrationPricing Default { get; } =
        new(new Rates([60, 100, 150, 200, 250], 20, 140, 10));

    private readonly Rates rates;
    private readonly int revision;
    private AcademyRegistrationPricing(Rates rates, int revision = 0)
    {
        this.rates = rates;
        this.revision = revision;
    }

    // Before the first staff publication the editor must also detect a reload of
    // any configured family tier. Published revisions protect against A → B → A.
    public string Version => revision > 0 ? FormattableString.Invariant($"db-{revision}") :
        "initial-" + string.Join("-", rates.Monthly.Append(rates.Registration).Append(rates.Kit)
            .Append(rates.Printing).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static bool Valid(int amount) => amount is >= 0 and <= 100_000;
    private static bool Valid(Rates? value) => value?.Monthly is { Length: 5 } && value.Monthly.All(Valid)
        && Valid(value.Registration) && Valid(value.Kit) && Valid(value.Printing);

    public static bool CanPublish(AcademyPricingChange change)
    {
        if (change.RequestId == Guid.Empty || change.ExpectedVersion is not {Length: > 0 and <= 100} ||
            !Valid(new Rates(change.Monthly, change.Registration, change.Kit, change.Printing))) return false;
        // A waived item or a lower total for more siblings requires a deliberate
        // Academy-wide exception. No individual applicant or private reason is recorded.
        return change.ConfirmException || (change.Registration > 0 && change.Kit > 0 && change.Printing > 0
            && change.Monthly[0] > 0 && change.Monthly.SequenceEqual(change.Monthly.Order()));
    }

    public static AcademyRegistrationPricing? Published(int revision, string? json)
    {
        if (revision <= 0 || json is null || Read(json) is not { } parsed) return null;
        return new(parsed.rates, revision);
    }


    public static AcademyRegistrationPricing? Read(string? setting)
    {
        if (setting is null) return Default;
        if (setting.Length > 1024) return null;
        try
        {
            var value = JsonSerializer.Deserialize<Rates>(setting, Strict);
            return Valid(value) ? new(value!) : null;
        }
        catch (JsonException) { return null; }
    }

    public AcademyRegistrationQuote Quote(int players)
    {
        if (players < 1 || players > rates.Monthly.Length)
            throw new ArgumentOutOfRangeException(nameof(players));
        var monthly = rates.Monthly[players - 1];
        var registration = players * rates.Registration;
        var kit = players * rates.Kit;
        var printing = players * rates.Printing;
        // A public change detector, never proof of payment or authorization.
        var version = FormattableString.Invariant(
            $"v1-{players}-{monthly}-{rates.Registration}-{rates.Kit}-{rates.Printing}");
        if (revision > 0) version = Version + "-" + version;
        return new(version, players, monthly, rates.Registration, rates.Kit, rates.Printing,
            registration, kit, printing, monthly + registration + kit + printing);
    }

    public AcademyRegistrationQuote[] AllQuotes() =>
        Enumerable.Range(1, rates.Monthly.Length).Select(Quote).ToArray();

    // Older clients could only have displayed the original rate card.
    public bool Matches(string? version, AcademyRegistrationQuote quote) =>
        version is null ? this == Default : version == quote.Version;
}

public sealed record AcademyRegistrationQuote(
    string Version, int Players, int MonthlyEur, int RegistrationFeeEur, int KitFeeEur,
    int PrintingFeeEur, int RegistrationTotalEur, int KitTotalEur, int PrintingTotalEur,
    int InitialTotalEur);


public sealed record AcademyPricingChange(Guid RequestId, string ExpectedVersion, int[] Monthly,
    int Registration, int Kit, int Printing, bool ConfirmException);

public sealed record AcademyPricingView(string Version, AcademyRegistrationQuote[] Quotes);
