using LefteriaFc.Api.Marketing;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class RegistrationPdfChecks
{
    public static void Run()
    {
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
        var pdf=AcademyRegistrationPdf.Render(child,Guid.NewGuid(),"fixture-policy",1,60,DateTimeOffset.UtcNow);
        if(pdf.Length<500||!pdf.AsSpan(0,5).SequenceEqual("%PDF-"u8))
            throw new InvalidOperationException("Real registration PDF could not be rendered.");
        child.SignatureData=Signature(false);
        try{AcademyRegistrationPdf.Render(child,Guid.NewGuid(),"fixture-policy",1,60,DateTimeOffset.UtcNow);}
        catch(InvalidDataException){return;}
        throw new InvalidOperationException("Blank canvas accepted as a registration signature.");
    }
}
