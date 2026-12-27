using System.Net.Http.Headers;
using System.Text.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PosProductMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string scope="?organization_id="+org;
        const string root="/api/admin/pos/products";
        const string alt="Συνθετική εικόνα προϊόντος";
        var manager=await database.SeedAsync(role:"manager",organizations:[org]);
        var editor=await database.SeedAsync(role:"editor",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        using var other=Client();
        using var deniedEditor=Client();
        var login=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(other,foreign);
        var editorLogin=await LoginAsync(deniedEditor,editor);
        var image=FixturePhoto(SKColors.Blue);
        var replacement=FixturePhoto(SKColors.Red);
        var key=Guid.NewGuid();
        var fixtureId=await database.SeedPosCatalogAsync();
        string? created=null;
        object Product(string? url,long version)=>new
        {
            category_id=fixtureId,name="FC fixture item",image_url=url,active=true,
            expected_version=version,variants=new[]{new {id="small",name="Small",cost_cents=40,price_cents=150}}
        };
        async Task<HttpResponseMessage> Upload(string id,HttpClient target,string? cookie,byte[] bytes,Guid requestKey,bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+"/"+id+"/media"+scope,form);
            request.Headers.Add("Idempotency-Key",requestKey.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(!trusted)request.Headers.Remove("Origin");
            return await target.SendAsync(request);
        }
        async Task<byte[]> Read(string url,HttpClient target,string? cookie,int expected)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            Require((int)response.StatusCode==expected,"Private POS product image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Private POS image was cacheable.");
            if(expected!=200)return [];
            Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                "Product image preview was not a raster.");
            return await response.Content.ReadAsByteArrayAsync();
        }
        async Task AssertCatalog(string? url,long version)
        {
            using var response=await GetAsync(client,PosCatalogPath,login.Cookie);
            var body=await ExpectJsonAsync(response,200);
            var item=body.GetProperty("products").EnumerateArray().Single(p=>p.GetProperty("id").GetString()==fixtureId);
            Require(item.GetProperty("image_url").GetString()==url&&item.GetProperty("version").GetInt64()==version,
                "Private product image/version did not match the saved catalog.");
            Require(item.GetProperty("variants")[0].GetProperty("price_cents").GetInt32()==150&&
                item.GetProperty("variants")[0].GetProperty("cost_cents").GetInt32()==40,
                "Product image edit changed pricing.");
        }
        try
        {
            await database.VerifyPosImageRecoveryAsync(manager,WebAdminDatabaseFixture.PosImageRecoveryCase.Empty);
            using(var rejected=await Upload(fixtureId,client,login.Cookie,image,key,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload(fixtureId,client,null,image,key))
                await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload(fixtureId,other,otherLogin.Cookie,image,key))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload POS media.");
            using(var rejected=await Upload(fixtureId,deniedEditor,editorLogin.Cookie,image,key))
                await ExpectStatusAsync(rejected,403);
            using(var rejected=await Upload("missing_"+Guid.NewGuid().ToString("N"),client,login.Cookie,image,key))
                await ExpectJsonAsync(rejected,404,"pos_product_not_found");
            string url;
            using(var saved=await Upload(fixtureId,client,login.Cookie,image,key))
            {
                var body=await ExpectJsonAsync(saved,200);
                url=body.GetProperty("url").GetString()!;
                Require(url=="/api/media/"+body.GetProperty("asset_id").GetGuid().ToString("D")+"/original",
                    "POS upload returned a noncanonical asset reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "Product image was unexpectedly upscaled.");
            }
            await database.VerifyPosImageRecoveryAsync(manager,WebAdminDatabaseFixture.PosImageRecoveryCase.Staged);
            using(var replay=await Upload(fixtureId,client,login.Cookie,image,key))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,
                    "POS image idempotent retry changed the asset.");
            var bytes=await Read(url,client,login.Cookie,200);
            Require(bytes.Length>0,"Staged product image was empty.");
            await Read(url,client,null,404);
            await Read(url,other,otherLogin.Cookie,404);
            await Read(url,deniedEditor,editorLogin.Cookie,404);
            // The seeded product may have a legacy HTTPS image; staging must
            // leave its existing image and version unchanged.
            string? before;
            using(var initial=await GetAsync(client,PosCatalogPath,login.Cookie))
            {
                var data=await ExpectJsonAsync(initial,200);
                var item=data.GetProperty("products").EnumerateArray().Single(p=>p.GetProperty("id").GetString()==fixtureId);
                before=item.GetProperty("image_url").GetString();
                Require(before!=url&&item.GetProperty("version").GetInt64()==0,"Staging changed the product.");
            }
            using(var newProduct=await SaveProduct(client,login.Cookie,HttpMethod.Post,PosProducts,ProductPayload(fixtureId)))
                created=(await ExpectJsonAsync(newProduct,200)).GetProperty("id").GetString()!;
            using(var wrong=await SaveProduct(client,login.Cookie,HttpMethod.Put,root+"/"+created+scope,Product(url,0)))
                await ExpectJsonAsync(wrong,422,"pos_product_media_reference_invalid");
            using(var foreignSave=await SaveProduct(other,otherLogin.Cookie,HttpMethod.Put,
                root+"/"+fixtureId+"?organization_id=lefteria_fc_academy",Product(url,0)))
                await ExpectJsonAsync(foreignSave,422,"pos_product_media_reference_invalid");

            using(var saved=await SaveProduct(client,login.Cookie,HttpMethod.Put,root+"/"+fixtureId+scope,Product(url,0)))
                Require((await ExpectJsonAsync(saved,200)).GetProperty("version").GetInt64()==1,"Product image save version differs.");
            await database.VerifyPosImageRecoveryAsync(manager,WebAdminDatabaseFixture.PosImageRecoveryCase.Attached);
            await AssertCatalog(url,1);
            Require((await Read(url,client,login.Cookie,200)).AsSpan().SequenceEqual(bytes),"Saved product bytes differed from preview.");
            await Read(url,client,null,404);

            string nextUrl;
            using(var staged=await Upload(fixtureId,client,login.Cookie,replacement,Guid.NewGuid()))
                nextUrl=(await ExpectJsonAsync(staged,200)).GetProperty("url").GetString()!;
            Require(nextUrl!=url,"Replacement reused the old asset.");
            await AssertCatalog(url,1);
            using(var stale=await SaveProduct(client,login.Cookie,HttpMethod.Put,root+"/"+fixtureId+scope,Product(nextUrl,0)))
                await ExpectJsonAsync(stale,409,"pos_product_version_conflict");
            await AssertCatalog(url,1);
            using(var saved=await SaveProduct(client,login.Cookie,HttpMethod.Put,root+"/"+fixtureId+scope,Product(nextUrl,1)))
                Require((await ExpectJsonAsync(saved,200)).GetProperty("version").GetInt64()==2,"Replacement version differs.");
            await AssertCatalog(nextUrl,2);
            await Read(nextUrl,client,null,404);
            using(var removed=await SaveProduct(client,login.Cookie,HttpMethod.Put,root+"/"+fixtureId+scope,Product(null,2)))
                Require((await ExpectJsonAsync(removed,200)).GetProperty("version").GetInt64()==3,"Removal version differs.");
            await database.VerifyPosImageRecoveryAsync(manager,WebAdminDatabaseFixture.PosImageRecoveryCase.Staged);
            await AssertCatalog(null,3);
            await Read(nextUrl,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(manager,org);
            await Read(nextUrl,client,login.Cookie,404);
        }
        finally
        {
            await database.DeletePosProductMediaFixtureAsync(manager,fixtureId);
            if(created is not null)await database.CleanupCreatedProductAsync(org,created);
            await database.CleanupPosCatalogAsync(fixtureId);
        }
    }
}
