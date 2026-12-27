using LefteriaFc.Api.Marketing;
using LefteriaFc.Application.Marketing;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class RegistrationPdfChecks
{
    private static AcademyRegistrationQuote CheckQuotes()
    {
        var original = AcademyRegistrationPricing.Read(null)!;
        var quotes = original.AllQuotes();
        if (!quotes.Select(q => q.MonthlyEur).SequenceEqual([60, 100, 150, 200, 250]) ||
            !quotes.Select(q => q.InitialTotalEur).SequenceEqual([230, 440, 660, 880, 1100]) ||
            !original.Matches(null, quotes[0]) || original.Matches("", quotes[0]))
            throw new InvalidOperationException("Original registration terms or legacy compatibility changed.");
        foreach (var invalid in new[] { "", "null", "{}",
            """{"monthly":[1,2],"registration":20,"kit":140,"printing":10}""",
            """{"monthly":[1,2,3,4,5],"registration":20,"kit":-1,"printing":10}""",
            """{"monthly":[1,2,3,4,5],"registration":20,"kit":140}""",
            """{"monthly":[1,2,3,4,5],"registration":20,"kit":140,"printing":1,"printing":10}""" })
            if (AcademyRegistrationPricing.Read(invalid) != null)
                throw new InvalidOperationException("Malformed pricing configuration accepted.");
        var updated = AcademyRegistrationPricing.Read(
            """{"monthly":[68,120,190,245,310],"registration":22,"kit":125,"printing":9}""")!;
        var two = updated.Quote(2);
        if (two.InitialTotalEur != 432 || two.RegistrationTotalEur != 44 ||
            two.KitTotalEur != 250 || two.PrintingTotalEur != 18 ||
            !updated.Matches(two.Version, two) || updated.Matches(null, two) ||
            updated.Matches(quotes[1].Version, two) || updated.Matches(updated.Quote(1).Version, two))
            throw new InvalidOperationException("Accepted stale terms or miscalculated a custom family quote.");
        var card = new AcademyPricingChange(Guid.NewGuid(), original.Version, [60,100,150,200,250],20,140,10,false);
        if (!AcademyRegistrationPricing.CanPublish(card) ||
            AcademyRegistrationPricing.CanPublish(card with { Monthly = [60,59,80,100,110] }) ||
            AcademyRegistrationPricing.CanPublish(card with { Printing = 0 }) ||
            !AcademyRegistrationPricing.CanPublish(card with { Printing = 0, ConfirmException = true }) ||
            AcademyRegistrationPricing.CanPublish(card with { Kit = -1, ConfirmException = true }) ||
            AcademyRegistrationPricing.CanPublish(card with { Monthly = [60,100] }) ||
            AcademyRegistrationPricing.CanPublish(card with { RequestId = Guid.Empty }))
            throw new InvalidOperationException("Invalid registration pricing publication policy.");
        const string same = """{"monthly":[60,100,150,200,250],"registration":20,"kit":140,"printing":10}""";
        var first = AcademyRegistrationPricing.Published(1,same)!;
        var restored = AcademyRegistrationPricing.Published(3,same)!;
        if (first.Matches(null,first.Quote(1)) || first.Matches(original.Quote(1).Version,first.Quote(1))
            || restored.Matches(first.Quote(1).Version,restored.Quote(1))
            || first.Version != "db-1" || first.Quote(2).InitialTotalEur != 440)
            throw new InvalidOperationException("Stale public pricing accepted after publication or recovery.");
        return updated.Quote(1);
    }

    public static void Run()
    {
        var quote = CheckQuotes();
        if(!AcademyRegistrationEndpoints.ValidMedicalDescription("First line\r\nSecond line\tDosage")||
            AcademyRegistrationEndpoints.ValidMedicalDescription("bad\0control")||
            AcademyRegistrationEndpoints.ValidMedicalDescription(" \n\t ")||
            AcademyRegistrationEndpoints.ValidMedicalDescription(new string('x',1501)))
            throw new InvalidOperationException("Medical description policy rejected valid multiline content or accepted invalid controls.");

        foreach(var phone in new[]{"99123456","99 123 456","+357 (99) 123-456","0035799123456","+359888123456"})
            if(!AcademyRegistrationEndpoints.ValidRegistrationPhone(phone))
                throw new InvalidOperationException("Valid registration phone rejected.");
        foreach(var phone in new string?[]{null,"","1234567","000000000","99x123456","+0035799123456","99+123456","99\n123456",new string('1',16),new string(' ',25)+"99123456"})
            if(AcademyRegistrationEndpoints.ValidRegistrationPhone(phone))
                throw new InvalidOperationException("Invalid registration phone accepted.");

        string Signature(bool drawn)
        {
            using var bitmap=new SKBitmap(600,150);
            using(var canvas=new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                if(drawn)
                {
                    using var paint=new SKPaint{Color=SKColors.Black,StrokeWidth=4,IsAntialias=true};
                    canvas.DrawLine(20,100,180,30,paint);
                    canvas.DrawLine(180,30,300,120,paint);
                }
            }
            using var image=SKImage.FromBitmap(bitmap);
            using var data=image.Encode(SKEncodedImageFormat.Png,100);
            return "data:image/png;base64,"+Convert.ToBase64String(data.ToArray());
        }
        var child=new AcademyRegistrationRequest{
            PlayerFirstName="Fixture",PlayerLastName="Player",PlayerDob="2016-05-01",
            PlayerGender="male",ParentName="Fixture Guardian",ParentRelationship="Κηδεμόνας",
            HasAllergies=true,AllergiesDetails="First line\nSecond line",
            PreferredNumber="7",PreferredPrintName="FIXTURE",KoaHealthCardStatus="no",
            ConsentParticipation=true,ConsentMedicalAuth=true,ConsentGdpr=true,
            ConsentMedia="no",ConsentLiability=true,ConsentFinancial=true,
            PaymentMethod="cash",SignatureDate="2026-12-01",SignatureData=Signature(true)
        };
        var pdf=AcademyRegistrationPdf.Render(child,Guid.NewGuid(),"fixture-policy",quote,DateTimeOffset.UtcNow);
        if(pdf.Length<500||!pdf.AsSpan(0,5).SequenceEqual("%PDF-"u8))
            throw new InvalidOperationException("Real registration PDF could not be rendered.");
        child.SignatureData=Signature(false);
        try{AcademyRegistrationPdf.Render(child,Guid.NewGuid(),"fixture-policy",quote,DateTimeOffset.UtcNow);}
        catch(InvalidDataException){return;}
        throw new InvalidOperationException("Blank canvas accepted as a registration signature.");
    }
}
