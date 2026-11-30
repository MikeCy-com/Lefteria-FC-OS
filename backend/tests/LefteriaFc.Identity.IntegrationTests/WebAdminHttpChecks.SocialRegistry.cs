using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SocialRegistryAsync()
    {
        const string fc="lefteria_fc",academy="lefteria_fc_academy";
        var both=await database.SeedAsync(role:"super_admin",organizations:[fc,academy]);
        var firstOnly=await database.SeedAsync(role:"super_admin",organizations:[fc]);
        var marketer=await database.SeedAsync(role:"marketing",organizations:[academy]);
        using var a=Client();using var b=Client();using var c=Client();
        var login=await LoginAsync(a,both);
        var other=await LoginAsync(b,firstOnly);
        var marketing=await LoginAsync(c,marketer);
        const string settings="/api/admin/settings/social?organization_id=lefteria_fc_academy";
        using(var response=await GetAsync(a,settings,login.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            Require(json.GetProperty("organization_id").GetString()==academy&&!json.GetProperty("meta_configured").GetBoolean(),
                "Default environment must not enable live Meta consent.");
        }
        using(var response=await GetAsync(b,settings,other.Cookie))
            await ExpectJsonAsync(response,403,"not_authorized");
        using(var response=await GetAsync(c,settings,marketing.Cookie))
            await ExpectJsonAsync(response,403,"not_authorized");
        using(var request=Mutation("/api/admin/settings/social/meta/start?organization_id=lefteria_fc_academy",
            System.Net.Http.Json.JsonContent.Create(new{})))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await a.SendAsync(request);
            await ExpectJsonAsync(response,503,"social_meta_unconfigured");
        }
        string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(value)));
        string State()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        string digest=Hash(login.Token),foreign=Hash(other.Token),nonAdmin=Hash(marketing.Token);
        var state=State();var alternate=State();var rejectedState=State();
        var page=RandomNumberGenerator.GetInt32(100000000,999999999).ToString(System.Globalization.CultureInfo.InvariantCulture)+
            RandomNumberGenerator.GetInt32(100000000,999999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var secondPage=page+"1";
        // Disposable ciphertext-shaped fixture only. The separate vault tests
        // exercise real authenticated encryption; no provider is contacted here.
        string envelope=Convert.ToBase64String(RandomNumberGenerator.GetBytes(80));
        string Candidates(string id,string name)=>JsonSerializer.Serialize(new[]{new{
            id,name,envelope,tasks=new[]{"CREATE_CONTENT","MODERATE"},instagram_id=(string?)null}});
        using var scope=factory.Services.CreateScope();
        var store=scope.ServiceProvider.GetRequiredService<WebAdminConnections>();
        async Task<object?> Run(string sql,params (string Name,object Value)[] parameters)
        {
            await using var db=await store.OpenAsync(CancellationToken.None);
            await using var cmd=new NpgsqlCommand(sql,db);
            foreach(var p in parameters)cmd.Parameters.AddWithValue(p.Name,p.Value);
            return await cmd.ExecuteScalarAsync();
        }
        async Task Denied(string code,Func<Task<object?>> call)
        {
            try{await call();}
            catch(PostgresException e) when(e.SqlState==code){return;}
            throw new InvalidOperationException("Expected social registry denial.");
        }
        Task<object?> Begin(string d,string owner,string st)=>Run("SELECT marketing.social_authorization_begin(@d,@o,@s)",("d",d),("o",owner),("s",st));
        Task<object?> Consume(string d,string st)=>Run("SELECT marketing.social_authorization_consume(@d,@s)",("d",d),("s",st));
        Task<object?> Stage(string d,string owner,string st,string body)=>Run("SELECT marketing.social_authorization_stage(@d,@o,@s,@j::jsonb)",("d",d),("o",owner),("s",st),("j",body));
        Task<object?> Read(string d,string owner)=>Run("SELECT marketing.social_settings_read(@d,@o)::text",("d",d),("o",owner));
        Task<object?> Select(string d,string owner,string id)=>Run("SELECT marketing.social_authorization_select(@d,@o,@p)::text",("d",d),("o",owner),("p",id));
        Task<object?> Disconnect(string d,string owner,Guid id,int rev)=>Run("SELECT marketing.social_connection_disconnect(@d,@o,@id,@r)",("d",d),("o",owner),("id",id),("r",rev));
        await Denied("42501",()=>Begin(nonAdmin,academy,rejectedState));
        await Denied("42501",()=>Begin(foreign,academy,rejectedState));
        Require(await Begin(digest,academy,state) is true,"Consent state creation failed.");
        await Denied("42501",()=>Consume(foreign,state));
        Require((string?)await Consume(digest,state)==academy,"Consent lost its owner.");
        await Denied("42501",()=>Consume(digest,state));
        await Denied("42501",()=>Stage(digest,fc,state,Candidates(page,"Academy fixture")));
        Require(await Stage(digest,academy,state,Candidates(page,"Academy fixture")) is true,"Candidate stage failed.");
        await Denied("42501",()=>Stage(digest,academy,state,Candidates(page,"Replay")));
        var read=(string)(await Read(digest,academy))!;
        Require(!read.Contains(envelope,StringComparison.Ordinal)&&!read.Contains("envelope",StringComparison.Ordinal),"Credential envelope leaked.");
        using(var doc=JsonDocument.Parse(read))
            Require(doc.RootElement.GetProperty("candidates").EnumerateArray().Any(x=>x.GetProperty("id").GetString()==page),"Exact candidate missing.");
        await Denied("42501",()=>Select(digest,academy,secondPage));
        var selected=(string)(await Select(digest,academy,page))!;
        Guid id;int revision;
        using(var doc=JsonDocument.Parse(selected))
        {
            id=doc.RootElement.GetProperty("id").GetGuid();revision=doc.RootElement.GetProperty("revision").GetInt32();
            Require(doc.RootElement.GetProperty("organization_id").GetString()==academy&&revision==1,"Incorrect selected owner.");
        }
        await Denied("42501",()=>Select(digest,academy,page));
        Require(await Begin(digest,fc,alternate) is true,"First Team state failed.");
        Require((string?)await Consume(digest,alternate)==fc,"First Team callback owner mismatch.");
        Require(await Stage(digest,fc,alternate,Candidates(page,"Wrong organization fixture")) is true,"First Team stage failed.");
        await Denied("40001",()=>Select(digest,fc,page));
        var firstState=State();
        Require(await Begin(digest,fc,firstState) is true,"Second authorization failed.");
        Require((string?)await Consume(digest,firstState)==fc,"First Team state mismatch.");
        Require(await Stage(digest,fc,firstState,Candidates(secondPage,"First Team fixture")) is true,"First Team candidate failed.");
        Require(await Select(digest,fc,secondPage) is string,"First Team connection failed.");
        using(var first=JsonDocument.Parse((string)(await Read(digest,fc))!))
            Require(first.RootElement.GetProperty("connections").EnumerateArray().All(x=>x.GetProperty("external_account_id").GetString()!=page),"Academy connection leaked.");
        await Denied("40001",()=>Disconnect(digest,fc,id,revision));
        await Denied("42501",()=>Disconnect(nonAdmin,academy,id,revision));
        Require(await Disconnect(digest,academy,id,revision) is true,"Local disconnection failed.");
        await Denied("40001",()=>Disconnect(digest,academy,id,revision));
        using(var disconnected=JsonDocument.Parse((string)(await Read(digest,academy))!))
            Require(disconnected.RootElement.GetProperty("connections").EnumerateArray().Any(x=>x.GetProperty("id").GetGuid()==id&&!x.GetProperty("authorized").GetBoolean()),"Connection still authorized.");
        // Revocation must win even if the state was issued while authorized.
        var revocationState=State();
        Require(await Begin(digest,academy,revocationState) is true,"Revocation fixture state failed.");
        await database.RevokeOrganizationAsync(both,academy);
        await Denied("42501",()=>Consume(digest,revocationState));
        await Denied("42501",()=>Read(digest,academy));
        await Denied("42501",()=>Run("SELECT credential_envelope FROM marketing.social_connections LIMIT 1"));
        await Denied("42501",()=>Run("SELECT candidates FROM marketing.social_authorizations LIMIT 1"));
    }
}
