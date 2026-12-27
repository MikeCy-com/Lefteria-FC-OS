using System.Net.Http.Json;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task OptionalSmsSecondFactorAsync()
    {
        const string root="/api/admin/auth/profile/sms-2fa";
        const string phone="+35799000017";
        const string loginBegin="/api/admin/auth/sms/login";
        const string loginVerify="/api/admin/auth/sms/verify";
        var account=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        var login=await LoginAsync(client,account);
        var plainCookie=login.Cookie;
        async Task<HttpResponseMessage> Post(string path,object payload,string? cookie=null)
        {
            using var request=Mutation(path,JsonContent.Create(payload));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await client.SendAsync(request);
        }
        async Task AssertSetting(string cookie,bool enabled,bool approved)
        {
            using var response=await GetAsync(client,root,cookie);
            var body=await ExpectJsonAsync(response,200);
            Require(body.GetProperty("enabled").GetBoolean()==enabled &&
                body.GetProperty("phone_approved").GetBoolean()==approved,"Unexpected optional SMS setting.");
        }
        async Task<string> Challenge(HttpResponseMessage response)
        {
            var body=await ExpectJsonAsync(response,202);
            Require(!response.Headers.Contains("Set-Cookie"),"A pending SMS challenge issued a cookie.");
            return body.GetProperty("challenge_token").GetString() ?? throw new InvalidOperationException("Missing challenge.");
        }
        var credentials=new {username=account.Username,password=WebAdminDatabaseFixture.Password};
        await AssertSetting(plainCookie,false,false);
        using(var response=await Post(root+"/request",new {current_password=WebAdminDatabaseFixture.Password,enabled=true},plainCookie))
            await ExpectJsonAsync(response,503,"admin_sms_unavailable");
        await database.ApproveSmsFixturePhoneAsync(account,phone);
        await AssertSetting(plainCookie,false,true);
        using(var response=await Post(root+"/request",new {current_password="incorrect-fictional-password",enabled=true},plainCookie))
            await ExpectJsonAsync(response,403,"current_password_invalid");

        try
        {
            factory.Sms.Arm(phone);
            string enableChallenge;
            using(var response=await Post(root+"/request",new {current_password=WebAdminDatabaseFixture.Password,enabled=true},plainCookie))
                enableChallenge=await Challenge(response);
            var code=factory.Sms.TakeCode();
            await AssertSetting(plainCookie,false,true);
            using(var response=await Post(loginVerify,new {challenge_token=enableChallenge,code}))
                await ExpectJsonAsync(response,401,"admin_sms_invalid");
            using(var response=await Post(root+"/confirm",new {challenge_token=enableChallenge,code,enabled=true},plainCookie))
                await ExpectStatusAsync(response,204);
            using(var response=await GetAsync(client,MePath,plainCookie))
                await ExpectStatusAsync(response,401);
            using(var response=await AttemptAsync(client,account.Username,WebAdminDatabaseFixture.Password))
                await ExpectJsonAsync(response,403,"admin_sms_required");

            await database.AdvanceSmsFixtureCooldownAsync(account);
            factory.Sms.Arm(phone,false);
            using(var response=await Post(loginBegin,credentials))
                await ExpectJsonAsync(response,503,"admin_sms_unavailable");
            _=factory.Sms.TakeCode();
            await database.AdvanceSmsFixtureCooldownAsync(account);
            factory.Sms.Arm(phone);
            string loginChallenge;
            using(var response=await Post(loginBegin,credentials))
                loginChallenge=await Challenge(response);
            code=factory.Sms.TakeCode();
            using(var response=await Post(loginVerify,new {challenge_token=loginChallenge,code=code=="000000"?"000001":"000000"}))
                await ExpectJsonAsync(response,401,"admin_sms_invalid");
            string smsCookie;
            using(var response=await Post(loginVerify,new {challenge_token=loginChallenge,code}))
            {
                var body=await ExpectJsonAsync(response,200);
                Require(body.GetProperty("user").GetProperty("id").GetGuid()==account.Id,"SMS selected another staff account.");
                Require(response.Headers.TryGetValues("Set-Cookie",out var values),"Verified SMS did not issue a cookie.");
                smsCookie=values!.Single().Split(';')[0];
                Require(smsCookie.StartsWith(WebAdminApplicationFactory.CookieName+"=",StringComparison.Ordinal),"Incorrect session cookie.");
            }
            using(var response=await Post(loginVerify,new {challenge_token=loginChallenge,code}))
                await ExpectJsonAsync(response,401,"admin_sms_invalid");
            await AssertSetting(smsCookie,true,true);

            await database.AdvanceSmsFixtureCooldownAsync(account);
            factory.Sms.Arm(phone);
            string disableChallenge;
            using(var response=await Post(root+"/request",new {current_password=WebAdminDatabaseFixture.Password,enabled=false},smsCookie))
                disableChallenge=await Challenge(response);
            code=factory.Sms.TakeCode();
            using(var response=await Post(root+"/confirm",new {challenge_token=disableChallenge,code,enabled=false},smsCookie))
                await ExpectStatusAsync(response,204);
            using(var response=await GetAsync(client,MePath,smsCookie))
                await ExpectStatusAsync(response,401);
            var restored=await LoginAsync(client,account);
            await AssertSetting(restored.Cookie,false,true);
        }
        finally {factory.Sms.Disarm();}
    }
}
