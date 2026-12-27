using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PublicShopMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string academy="lefteria_fc_academy";
        const string root="/api/admin/website/shop-products";
        const string id="shop-fixture-shared";
        const string original="https://fixture.invalid/original.png";
        const string scope="?organization_id="+org;
        var manager=await database.SeedAsync(role:"manager",organizations:[org]);
        var editor=await database.SeedAsync(role:"editor",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:[academy]);
        using var client=Client();using var deniedEditor=Client();using var other=Client();
        var login=await LoginAsync(client,manager);
        var editorLogin=await LoginAsync(deniedEditor,editor);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);var replacement=FixturePhoto(SKColors.Red);
        var requestKey=Guid.NewGuid();
        var basis=await database.ImportClubFixtureAsync();
        async Task<HttpResponseMessage> Upload(string product,HttpClient target,string? cookie,byte[] bytes,Guid key)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent("Συνθετικό προϊόν",System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+"/"+product+"/media"+scope,form);
            request.Headers.Add("Idempotency-Key",key.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await target.SendAsync(request);
        }
        async Task<JsonElement> Save(string product,HttpClient target,string cookie,string owner,long revision,Guid? asset,string? variant,int expected=200)
        {
            using var request=Mutation(root+"/"+product+"/image?organization_id="+owner,
                JsonContent.Create(new {expected_version=revision,asset_id=asset,variant}));
            request.Method=HttpMethod.Put;request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            return await ExpectJsonAsync(response,expected);
        }
        async Task<byte[]> Read(string url,HttpClient target,string? cookie,int expected)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            Require((int)response.StatusCode==expected,"Public merchandise image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Managed merchandise image was cacheable.");
            return expected==200?await response.Content.ReadAsByteArrayAsync():[];
        }
        async Task AssertProduct(string owner,string expectedUrl)
        {
            using var response=await client.GetAsync("/api/public/sections?organization_id="+owner);
            await ExpectStatusAsync(response,200);
            using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            var product=json.RootElement.GetProperty("products").EnumerateArray().Single(p=>p.GetProperty("id").GetString()==id);
            Require(product.GetProperty("image_url").GetString()==expectedUrl&&
                decimal.Parse(product.GetProperty("price").ToString(),System.Globalization.CultureInfo.InvariantCulture)==25.50m&&
                product.GetProperty("in_stock").GetBoolean()&&product.GetProperty("sizes").GetArrayLength()==2,
                "Image override changed imported product price, inventory or sizes.");
        }
        try
        {
            await database.ImportShopImageSectionsFixtureAsync(basis);
            await database.VerifyShopImageRecoveryAsync(manager,initiallyEmpty:true);
            using(var rejected=await GetAsync(deniedEditor,root+scope,editorLogin.Cookie))await ExpectStatusAsync(rejected,403);
            using(var rejected=await Upload(id,client,null,image,requestKey))await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload(id,other,otherLogin.Cookie,image,requestKey))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload merchandise image.");
            using(var rejected=await Upload("missing-product",client,login.Cookie,image,requestKey))
                await ExpectJsonAsync(rejected,404,"shop_product_not_found");
            await AssertProduct(org,original);await AssertProduct(academy,original);
            string url;Guid asset;
            using(var staged=await Upload(id,client,login.Cookie,image,requestKey))
            {
                var body=await ExpectJsonAsync(staged,200);url=body.GetProperty("url").GetString()!;
                asset=body.GetProperty("asset_id").GetGuid();
                Require(url=="/api/media/"+asset.ToString("D")+"/original","Noncanonical merchandise image.");
            }
            await database.VerifyShopImageRecoveryAsync(manager,initiallyEmpty:false);
            using(var replay=await Upload(id,client,login.Cookie,image,requestKey))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,"Merchandise upload replay changed asset.");
            var bytes=await Read(url,client,login.Cookie,200);
            Require(bytes.Length>0,"Staged merchandise image was empty.");
            await Read(url,client,null,404);await Read(url,other,otherLogin.Cookie,404);
            await AssertProduct(org,original);
            Require((await Save("shop-fixture-other",client,login.Cookie,org,0,asset,"original",422)).GetProperty("code").GetString()
                =="shop_product_media_reference_invalid","Cross-product image reference was accepted.");
            await Save(id,other,otherLogin.Cookie,academy,0,asset,"original",422);
            var first=await Save(id,client,login.Cookie,org,0,asset,"original");
            Require(first.GetProperty("version").GetInt64()==1&&first.GetProperty("image_url").GetString()==url,"Image save revision differs.");
            await database.VerifyShopImageRecoveryAsync(manager,initiallyEmpty:false);
            Require((await Read(url,client,null,200)).AsSpan().SequenceEqual(bytes),"Public merchandise bytes differ from preview.");
            await AssertProduct(org,url);await AssertProduct(academy,original);
            using(var listed=await GetAsync(client,root+scope,login.Cookie))
            {
                var body=await ExpectJsonAsync(listed,200);
                var item=body.GetProperty("products").EnumerateArray().Single(p=>p.GetProperty("id").GetString()==id);
                Require(item.GetProperty("version").GetInt64()==1&&item.GetProperty("has_override").GetBoolean()&&
                    !item.TryGetProperty("price",out _),"Image editor projection differs.");
            }
            string nextUrl;Guid nextAsset;
            using(var staged=await Upload(id,client,login.Cookie,replacement,Guid.NewGuid()))
            {
                var body=await ExpectJsonAsync(staged,200);nextUrl=body.GetProperty("url").GetString()!;
                nextAsset=body.GetProperty("asset_id").GetGuid();
            }
            await Read(nextUrl,client,null,404);await AssertProduct(org,url);
            await Save(id,client,login.Cookie,org,0,nextAsset,"original",409);
            await Read(nextUrl,client,null,404);
            await Save(id,client,login.Cookie,org,1,nextAsset,"original");
            await Read(url,client,null,404);await Read(nextUrl,client,null,200);await AssertProduct(org,nextUrl);
            await Save(id,client,login.Cookie,org,2,null,null);
            await database.VerifyShopImageRecoveryAsync(manager,initiallyEmpty:false);
            using(var restored=await GetAsync(client,root+scope,login.Cookie))
            {
                var body=await ExpectJsonAsync(restored,200);
                var item=body.GetProperty("products").EnumerateArray().Single(p=>p.GetProperty("id").GetString()==id);
                Require(item.GetProperty("version").GetInt64()==3&&!item.GetProperty("has_override").GetBoolean()&&
                    item.GetProperty("image_url").GetString()==original,"Restoring the original lost the image revision.");
            }
            await Read(nextUrl,client,null,404);await AssertProduct(org,original);
            await Read(nextUrl,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(manager,org);
            await Read(nextUrl,client,login.Cookie,404);
        }
        finally
        {
            await database.DeleteShopMediaFixtureAsync(manager);
            await database.CleanupClubFixtureAsync(basis);
        }
    }
}
