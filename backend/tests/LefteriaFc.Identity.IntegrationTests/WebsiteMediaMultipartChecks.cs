using System.Net.Http.Headers;
using System.Text;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.Http;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class WebsiteMediaMultipartChecks
{
    internal static async Task RunAsync()
    {
        const string greek="Προπόνηση της ΛΕΥΤΕΡΙΑΣ";
        byte[] image=[0xff,0xd8,0xff,0xd9]; // parser fixture only; codec validates real bytes separately
        using(var form=Create(Encoding.UTF8.GetBytes(greek),image))
        {
            var result=await ReadAsync(form);
            if(result.Alt!=greek || result.ContentType!="image/jpeg" || !result.Bytes.SequenceEqual(image))
                throw new InvalidOperationException("Greek multipart metadata or image bytes changed.");
        }
        foreach(var invalid in new[]{Array.Empty<byte>(),Encoding.UTF8.GetBytes("   "),
            Encoding.UTF8.GetBytes("line\nbreak"),Encoding.UTF8.GetBytes(new string('α',501)),
            new byte[]{0xc3,0x28},new byte[2001]})
        {
            using var form=Create(invalid,image);
            await RejectAsync(form,"media_alt_text_required");
        }
        using(var missing=new MultipartFormDataContent("lf-media-fixture"))
        {
            AddFile(missing,image);
            await RejectAsync(missing,"media_alt_text_required");
        }
        using(var extra=Create(Encoding.UTF8.GetBytes(greek),image))
        {
            AddFile(extra,image);
            await RejectAsync(extra,"media_upload_form_invalid");
        }
        using(var empty=Create(Encoding.UTF8.GetBytes(greek),[]))
            await RejectAsync(empty,"media_upload_form_invalid");
        Console.WriteLine("PASS Website CMS bounded UTF-8 multipart descriptions and single-file request contract.");
    }

    private static MultipartFormDataContent Create(byte[] alt,byte[] image)
    {
        var form=new MultipartFormDataContent("lf-media-fixture");
        form.Add(new ByteArrayContent(alt),"alt");
        AddFile(form,image);
        return form;
    }

    private static void AddFile(MultipartFormDataContent form,byte[] image)
    {
        var file=new ByteArrayContent(image);
        file.Headers.ContentType=new MediaTypeHeaderValue("image/jpeg");
        form.Add(file,"file","fixture.jpg");
    }

    private static async Task<(byte[] Bytes,string? ContentType,string Alt)> ReadAsync(MultipartFormDataContent form)
    {
        var request=new DefaultHttpContext().Request;
        var body=await form.ReadAsByteArrayAsync();
        using var stream=new MemoryStream(body);
        request.Body=stream;
        request.ContentLength=body.Length;
        request.ContentType=form.Headers.ContentType!.ToString();
        return await AdminWebsiteMediaEndpoints.ReadSingleImageAsync(request,CancellationToken.None);
    }

    private static async Task RejectAsync(MultipartFormDataContent form,string code)
    {
        try { await ReadAsync(form); }
        catch(WebAdminException error) when(error.Status==422 && error.Code==code) { return; }
        throw new InvalidOperationException("Website media multipart rejection failed: "+code);
    }
}
