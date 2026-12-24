using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Api.Payabl;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class PayablAdapterChecks
{
    public static async Task RunAsync()
    {
        var baseTime = DateTimeOffset.FromUnixTimeSeconds(1794260000);
        var values = new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["transactionid"]="118656640",["type"]="capture",["errorcode"]="0",
            ["timestamp"]=baseTime.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
        };
        const string secret = "sandbox-test-secret-not-real";
        var signature = SHA256.HashData(Encoding.UTF8.GetBytes(
            values["transactionid"] + values["type"] + values["errorcode"] + values["timestamp"] + secret));
        values["security"] = Convert.ToHexString(signature).ToLowerInvariant();
        Check(PayablSignature.Notification(values,secret,baseTime), "valid callback");
        Check(!PayablSignature.Notification(values,secret,baseTime.AddMinutes(16)), "expired callback");
        Check(!PayablSignature.Notification(values,secret+"other",baseTime), "invalid secret");
        values["errorcode"]="1";
        Check(!PayablSignature.Notification(values,secret,baseTime), "tampered error code");
        values["errorcode"]="0";
        values["type"]="refund";
        Check(!PayablSignature.Notification(values,secret,baseTime), "tampered type");
        values["type"]="capture";
        values["security"]="short";
        Check(!PayablSignature.Notification(values,secret,baseTime), "short signature");
        values["security"]=Convert.ToHexString(signature).ToLowerInvariant();

        // The extra Payabl fields are NOT included in the simplified
        // notification signature; verify their format and exact callback
        // order binding, then let PostgreSQL decide settlement state.
        var paymentId=Guid.Parse("9d3e279e-f8b7-4f76-b26b-d017c3f0f501");
        Check(PayablNotification.OrderId(paymentId).Length==30 &&
            PayablNotification.OrderId(paymentId).All(char.IsAsciiLetterOrDigit),
            "merchant order ID is provider-compliant");
        values["orderid"]=PayablNotification.OrderId(paymentId);
        values["amount"]="15.00";
        values["currency"]="EUR";
        values["payment_state"]="not_credited_yet";
        Check(PayablNotification.TryRead(values,paymentId,secret,baseTime,out var pending) &&
            pending is {PaymentState:"not_credited_yet",AmountCents:1500,Currency:"EUR"},
            "pending bank settlement has exact cents but does not mean paid");
        values["payment_state"]="credited";
        Check(PayablNotification.TryRead(values,paymentId,secret,baseTime,out var credited) &&
            credited is {PaymentState:"credited"}, "credited APM remains untrusted");
        values["payment_state"]="not_credited_yet";
        values["orderid"]=PayablNotification.OrderId(Guid.NewGuid());
        Check(!PayablNotification.TryRead(values,paymentId,secret,baseTime,out _),
            "cross-order callback refused despite otherwise valid signature");
        values["orderid"]=PayablNotification.OrderId(paymentId);
        foreach(var bad in new[]{"1e2","1.001","NaN","-1.00","1,00","1000001.00"})
        {
            values["amount"]=bad;
            Check(!PayablNotification.TryRead(values,paymentId,secret,baseTime,out _),
                "malformed callback amount must not change ledger");
        }
        values["amount"]="15.00";
        values["currency"]="USD";
        Check(PayablNotification.TryRead(values,paymentId,secret,baseTime,out var foreign) &&
            foreign is {Currency:"USD"}, "SQL must flag unexpected currency");
        values["currency"]="EUR";
        values["payment_state"]="pending;drop";
        Check(!PayablNotification.TryRead(values,paymentId,secret,baseTime,out _),
            "unrecognized settlement state format refused");
        values["payment_state"]="not_credited_yet";

        var paramsA = new Dictionary<string,string> {
            ["merchantid"]="unit_test",["amount"]="15.00",["currency"]="EUR",
            ["orderid"]="LFC-test"
        };
        var expected = Convert.ToHexString(SHA1.HashData(Encoding.ASCII.GetBytes(
            "15.00EURunit_testLFC-test" + secret))).ToLowerInvariant();
        Check(PayablSignature.Request(paramsA,secret)==expected, "ordered signature");

        var sent = 0;
        var handler = new FakeHandler(async request =>
        {
            sent++;
            Check(request.Method==HttpMethod.Post, "POST");
            Check(request.RequestUri?.AbsoluteUri=="https://sandbox.payabl.com/pay/payment/init", "sandbox endpoint");
            var payload = await request.Content!.ReadAsStringAsync();
            Check(payload.Contains("signature="), "signed request");
            Check(payload.Contains("payment_method=1"), "card-only hosted checkout");
            Check(request.Headers.Accept.Any(value=>value.MediaType=="application/x-www-form-urlencoded"), "provider form accept");
            Check(!payload.Contains("ccn=") && !payload.Contains("cvv="), "no card data");
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("errorcode=0&start_url=https%3A%2F%2Fsandbox.payabl.com%2Fpay%2Fcheckout%2F123&transactionid=104837274")
            };
        });
        var inactive = new PayablGateway(new HttpClient(handler),Options.Create(new PayablOptions()));
        Check(!inactive.Available, "provider disabled by default");
        var request = new PayablCheckoutRequest("LFC-test",1500,"EUR","test@example.com",
            "Test","Customer","127.0.0.1",
            "https://os.example.test/api/payabl/webhooks/abc/test",
            "https://os.example.test/admin/finance");
        try { await inactive.InitializeAsync(request,CancellationToken.None); throw new Exception("Disabled provider sent"); }
        catch(PayablUnavailableException) { }
        Check(sent==0,"disabled gateway makes no network calls");
        var sandboxClient = new HttpClient(handler);
        sandboxClient.DefaultRequestHeaders.Accept.ParseAdd("application/x-www-form-urlencoded");
        var enabled = new PayablGateway(sandboxClient,Options.Create(new PayablOptions {
            Enabled=true,Sandbox=true,MerchantId="unit_test",
            Secret=secret,PublicOrigin="https://os.example.test"
        }));
        Check(enabled.Available,"sandbox ready");
        var checkout = await enabled.InitializeAsync(request,CancellationToken.None);
        Check(checkout.TransactionId=="104837274" &&
              checkout.CheckoutUrl=="https://sandbox.payabl.com/pay/checkout/123", "verified HPP");
        Check(sent==1,"one request only");
        try { await enabled.InitializeAsync(request with { NotificationUrl="https://untrusted.invalid/notify" },
                  CancellationToken.None); throw new Exception("Unsafe origin accepted"); }
        catch (ArgumentException) { }
        Check(sent==1,"unsafe callback origin blocks network");
        try{
            await enabled.InitializeAsync(request with{OrderId=new string('A',31)},
                CancellationToken.None);
            throw new Exception("Oversized merchant order accepted");
        }catch(ArgumentException){}
        Check(sent==1,"merchant order length guard");

        // The SMS adapter cannot send without opt-in and cannot use an
        // arbitrary destination or an untrusted checkout URL.
        var smsCount=0;
        const string smsAccount="ACaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string smsService="MGbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string smsSecret="fake-twilio-auth-token-for-tests";
        var smsHandler=new FakeHandler(async outgoing=>{
            smsCount++;
            Check(outgoing.Method==HttpMethod.Post,"SMS method");
            Check(outgoing.RequestUri?.AbsoluteUri==
                "https://api.twilio.com/2010-04-01/Accounts/"+smsAccount+"/Messages.json",
                "Twilio API host");
            Check(outgoing.Headers.Authorization?.Scheme=="Basic","Twilio Basic authentication");
            var form=await outgoing.Content!.ReadAsStringAsync();
            Check(form.Contains("MessagingServiceSid="+smsService),"sender is the configured service");
            Check(form.Contains("To=%2B35799123456"),"SMS recipient is E164");
            Check(form.Contains("sandbox.payabl.com"),"SMS contains restricted Payabl link");
            return new HttpResponseMessage(HttpStatusCode.Created){
                Content=new StringContent("""{"sid":"SMcccccccccccccccccccccccccccccccc","status":"queued"}""")
            };
        });
        var smsDisabled=new TwilioPaymentSms(new HttpClient(smsHandler),
            Options.Create(new TwilioPaymentSmsOptions()));
        Check(!smsDisabled.Available,"Twilio disabled by default");
        try{
            await smsDisabled.SendAsync("+35799123456",
                "https://sandbox.payabl.com/pay/example","2026-11-01",1500,CancellationToken.None);
            throw new Exception("Disabled Twilio SMS sent");
        }catch(TwilioPaymentSmsUnavailableException){}
        Check(smsCount==0,"disabled SMS does not call network");
        var twilio=new TwilioPaymentSms(new HttpClient(smsHandler),
            Options.Create(new TwilioPaymentSmsOptions{
                Enabled=true,AccountSid=smsAccount,MessagingServiceSid=smsService,AuthToken=smsSecret
            }));
        Check(twilio.Available,"Twilio test-only opt-in");
        var smsSid=await twilio.SendAsync("+35799123456",
            "https://sandbox.payabl.com/pay/example","2026-11-01",1500,CancellationToken.None);
        Check(smsSid=="SMcccccccccccccccccccccccccccccccc"&&smsCount==1,"queued not delivered");
        foreach(var unsafeUrl in new[]{
            "https://untrusted.invalid/pay/example","http://sandbox.payabl.com/pay/example",
            "https://sandbox.payabl.com.evil.invalid/pay"
        }){
            try{
                await twilio.SendAsync("+35799123456",unsafeUrl,"2026-11-01",1500,CancellationToken.None);
                throw new Exception("Unsafe SMS link accepted");
            }catch(TwilioPaymentSmsUnavailableException){}
        }
        Check(smsCount==1,"unsafe SMS link blocked before network");


        // Source-matched A4 invoice PDF variants. The two render paths have
        // identical geometry but different verified payment status data.
        // No parent-supplied "paid" flag or card details enter the renderer.
        var invoiceId=Guid.Parse("aed1af4a-2df6-4d75-8e3f-6452d4412a18");
        var payerId=Guid.Parse("970769c9-1835-4e57-bfe7-e259338d8c2e");
        string invoiceJson(string status,string method,string? paidAt,string reference,
            string issuedAt="2026-11-01T12:00:00+00:00") =>
            System.Text.Json.JsonSerializer.Serialize(new
            {
                organization_id="lefteria_fc_academy",
                items=new[]{new{
                    id=invoiceId,organization_id="lefteria_fc_academy",
                    payer_identity_id=payerId,
                    player_id="academy-child-1",player_name="Child Test",
                    group_name="U10",payer_name="Test Parent",
                    payer_email="parent@example.invalid",payer_phone="+35799123456",
                    fee_month="2026-11-01",due_date="2026-11-05",
                    issued_at=issuedAt,
                    paid_at=paidAt,amount_cents=4500,currency="EUR",
                    status,payment_method=method,transaction_reference=reference,
                    payment_status=status=="paid"?"paid":"not_created"
                }}
            });
        foreach(var sample in new[]{
            invoiceJson("issued","unpaid",null,""),
            invoiceJson("review_required","unpaid",null,""),
            invoiceJson("paid","cash","2026-11-05T12:00:00+00:00",Guid.NewGuid().ToString("D")),
            invoiceJson("paid","card","2026-11-06T12:00:00+00:00","104837274"),
            invoiceJson("paid","bank","2026-11-07T12:00:00+00:00","B-2026-1"),
            invoiceJson("paid","online","2026-11-08T12:00:00+00:00","WEB-2026-1"),
            invoiceJson("paid","other","2026-11-08T12:00:00+00:00","OTHER-2026-1")
        }){
            var invoice=AcademyInvoicePdf.Parse(sample);
            var bytes=AcademyInvoicePdf.Render(invoice);
            Check(bytes.Length>500 && bytes.Length<2_000_000 &&
                Encoding.ASCII.GetString(bytes,0,5)=="%PDF-","branded invoice PDF");
        }
        try{
            AcademyInvoicePdf.Parse(invoiceJson("paid","unpaid",null,""));
            throw new Exception("Unverified paid invoice accepted");
        }catch(InvalidOperationException){}
        var twoRows=System.Text.Json.JsonSerializer.Serialize(new{
            organization_id="lefteria_fc_academy",
            items=new[]{System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
                invoiceJson("issued","unpaid",null,"")).GetProperty("items")[0],
                System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
                invoiceJson("issued","unpaid",null,"")).GetProperty("items")[0]}
        });
        try{
            AcademyInvoicePdf.Parse(twoRows);
            throw new Exception("Duplicate fee in PDF selection");
        }catch(InvalidOperationException){}

        // Multi-page invoices are grouped by one validated payer identity;
        // a manager cannot accidentally print another family's invoices
        // under the first parent's name.
        System.Text.Json.JsonElement Item(string json)
        {
            using var parsed=System.Text.Json.JsonDocument.Parse(json);
            return parsed.RootElement.GetProperty("items")[0].Clone();
        }
        string WithDifferentId(int number) =>
            invoiceJson("issued","unpaid",null,"").Replace(
                invoiceId.ToString("D"),
                Guid.Parse($"aed1af4a-2df6-4d75-8e3f-6452d4412a{number:D2}").ToString("D"),
                StringComparison.Ordinal);
        var repeatedLines=Enumerable.Range(0,4).Select(x=>Item(WithDifferentId(x))).ToArray();
        var mergedJson=System.Text.Json.JsonSerializer.Serialize(new {
            organization_id="lefteria_fc_academy",items=repeatedLines
        });
        var merged=AcademyInvoicePdf.Parse(mergedJson);
        Check(merged.Items.Count==4 &&
            AcademyInvoicePdf.Render(merged).Length>500,"multipage family invoice");
        // Extract the actual native PDF, not mocked browser response bytes or
        // a separate date formatter. Missing Poppler is a failed acceptance.
        async Task<string> PdfText(AcademyInvoiceBatch batch)
        {
            var path=Path.Combine(Path.GetTempPath(),$"lefteria-pdf-{Guid.NewGuid():N}.pdf");
            try
            {
                await File.WriteAllBytesAsync(path,AcademyInvoicePdf.Render(batch));
                var start=new System.Diagnostics.ProcessStartInfo("pdftotext")
                {
                    UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8
                };
                start.ArgumentList.Add("-layout");
                start.ArgumentList.Add(path);
                start.ArgumentList.Add("-");
                using var process=System.Diagnostics.Process.Start(start)
                    ?? throw new InvalidOperationException("PDF text extractor unavailable");
                var output=process.StandardOutput.ReadToEndAsync();
                var error=process.StandardError.ReadToEndAsync();
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch(OperationCanceledException) { process.Kill(entireProcessTree:true); throw; }
                Check(process.ExitCode==0,"native PDF text extraction: "+await error);
                return System.Text.RegularExpressions.Regex.Replace(await output,@"\s+"," ").Trim();
            }
            finally { File.Delete(path); }
        }
        const string cashReference="aed1aF4a-2dF6-4D75-8e3f-6452D4412a18";
        var settlementCases=new[]
        {
            ("2026-12-31T21:59:59+00:00","31/12/2026"),
            ("2026-12-31T22:00:00+00:00","01/01/2027"),
            ("2026-07-31T20:59:59+00:00","31/07/2026"),
            ("2026-07-31T21:00:00+00:00","01/08/2026")
        };
        foreach(var (instant,expectedSettlementDate) in settlementCases)
        {
            var batch=AcademyInvoicePdf.Parse(invoiceJson("paid","cash",instant,cashReference,"2026-12-31T22:00:00+00:00"));
            var printed=await PdfText(batch);
            Check(printed.Contains("Paid on (Cyprus): "+expectedSettlementDate,StringComparison.Ordinal),"Cyprus native settlement date");
            Check(printed.Contains("Receipt ref: "+cashReference,StringComparison.Ordinal),"native exact cash GUID");
            Check(printed.Contains("LFCA-2026-AED1AF",StringComparison.Ordinal) &&
                printed.Contains("Issued (UTC): 31/12/2026",StringComparison.Ordinal) &&
                printed.Contains("Due Date: 05/11/2026",StringComparison.Ordinal) &&
                printed.Contains("45.00",StringComparison.Ordinal),"unchanged native invoice identity/date/amount");
        }
        const string longRef="provider-lowercase-abcdefghijklmnopqrstuv-tail-sensitive";
        var providerText=await PdfText(AcademyInvoicePdf.Parse(
            invoiceJson("paid","card","2026-11-06T12:00:00+00:00",longRef)));
        Check(providerText.Contains("Reference excerpt: "+longRef[..29],StringComparison.Ordinal) &&
            !providerText.Contains(longRef,StringComparison.Ordinal) &&
            !providerText.Contains("tail-sensitive",StringComparison.OrdinalIgnoreCase),"provider excerpt preserves case and disclosure cap");
        string WithId(string json,int number)=>json.Replace(invoiceId.ToString("D"),
            Guid.Parse($"aed1af4a-2df6-4d75-8e3f-6452d4412a{number:D2}").ToString("D"),StringComparison.Ordinal);
        AcademyInvoiceBatch Batch(params string[] jsons)=>AcademyInvoicePdf.Parse(
            System.Text.Json.JsonSerializer.Serialize(new{organization_id="lefteria_fc_academy",
                items=jsons.Select(Item).ToArray()}));
        var paid1=invoiceJson("paid","cash","2026-07-31T21:00:00+00:00",cashReference);
        var paid2=WithId(invoiceJson("paid","card","2026-12-31T22:00:00+00:00",longRef),6);
        var combinedBatch=Batch(paid1,paid2);
        var expectedBundleId="LFCA-2026-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("|",combinedBatch.Items.OrderBy(x=>x.Id).Select(x=>x.Id.ToString("N"))))))[..6];
        var combined=await PdfText(combinedBatch);
        Check(combined.Contains("INVOICE SUMMARY",StringComparison.Ordinal) &&
            combined.Contains(expectedBundleId,StringComparison.Ordinal) &&
            combined.Contains("90.00",StringComparison.Ordinal) &&
            combined.Contains("Latest settlement (Cyprus): 01/01/2027",StringComparison.Ordinal) &&
            combined.Contains("See individual receipts for settlement details.",StringComparison.Ordinal) &&
            !combined.Contains("Transaction Ref:",StringComparison.Ordinal) &&
            !combined.Contains("Receipt ref:",StringComparison.Ordinal) &&
            !combined.Contains("Reference excerpt:",StringComparison.Ordinal) &&
            !combined.Contains(cashReference,StringComparison.Ordinal) &&
            !combined.Contains(longRef[..29],StringComparison.Ordinal),"native combined invoice summary is not a receipt");
        var mixed=await PdfText(Batch(paid1,WithDifferentId(7)));
        Check(mixed.Contains("Partially Paid",StringComparison.Ordinal) &&
            mixed.Contains("Amount Due:",StringComparison.Ordinal) &&
            mixed.Contains("45.00",StringComparison.Ordinal) &&
            !mixed.Contains("Latest settlement",StringComparison.Ordinal) &&
            !mixed.Contains("Receipt ref:",StringComparison.Ordinal),"native mixed invoice remains due summary");

        var changedOwner=WithDifferentId(5).Replace(payerId.ToString("D"),
            Guid.Parse("ac56005d-9fd8-47ce-8269-b97c2ee5c910").ToString("D"),
            StringComparison.Ordinal);
        var mixedFamilies=System.Text.Json.JsonSerializer.Serialize(new {
            organization_id="lefteria_fc_academy",
            items=new[]{repeatedLines[0],Item(changedOwner)}
        });
        try{
            AcademyInvoicePdf.Parse(mixedFamilies);
            throw new Exception("Cross-guardian combined PDF allowed");
        }catch(InvalidOperationException){}

        var rejected = new PayablGateway(
            new HttpClient(new FakeHandler(_ => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.Redirect)
                {
                    Headers = { Location = new Uri("https://untrusted.invalid/steal") }
                }))),
            Options.Create(new PayablOptions {
                Enabled=true,Sandbox=true,MerchantId="unit_test",
                Secret=secret,PublicOrigin="https://os.example.test"
            }));
        try { await rejected.InitializeAsync(request,CancellationToken.None);
              throw new Exception("Redirected provider response accepted"); }
        catch(PayablUnavailableException) { }

    }
    private static void Check(bool condition,string name)
    {
        if(!condition)throw new Exception("Payabl sandbox check failed: "+name);
    }
    private sealed class FakeHandler(Func<HttpRequestMessage,Task<HttpResponseMessage>> action)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,CancellationToken cancellationToken)=>action(request);
    }
}
