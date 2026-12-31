using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    // Local handler only. Never send a learner code or use a real provider.
    private sealed class SceneResponse : HttpMessageHandler
    {
        public int Calls;
        public bool Valid;
        public string Body, Mime="application/json";
        public HttpStatusCode Status=HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            ++Calls;
            byte[] data=await req.Content.ReadAsByteArrayAsync(cancel);
            Valid=req.Method==HttpMethod.Post &&
                req.RequestUri.AbsoluteUri=="https://playerx.lefteriafc.cy/api/playerx/reading/unity" &&
                req.Headers.CacheControl.NoStore && !req.Headers.Contains("Cookie") && req.Headers.Authorization==null &&
                req.Content.Headers.ContentType.MediaType=="application/json" &&
                Encoding.ASCII.GetString(data)=="{\"code\":\"ABCDEF0123456789\"}";
            return new HttpResponseMessage(Status) { Content=new StringContent(Body,Encoding.UTF8,Mime) };
        }
    }

    private static void CheckWeekly()
    {
        var fixture=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"weekly-scene.json"));
        WeeklyScene Read(string text)
        {
            var bytes=Encoding.UTF8.GetBytes(text);
            return WeeklyScene.Decode(bytes,bytes.Length);
        }
        var scene=Read(fixture);
        Check(scene!=null && scene.Version==21 && scene.Monday==new DateTime(2027,1,4) &&
              scene.Title=="Το κενό στον άξονα" && scene.Objective=="Κοίτα πίσω και παίξε στον ελεύθερο συμπαίκτη." &&
              scene.Field.Size==5 && scene.Role==FormatRole.Midfield && scene.Controlled==2 && scene.Owner==1,
              "weekly exact PlayerX wire example");
        var game=new FormatGame(scene);
        Check(game.Owner==1 && game.Controlled==2 && game.Players[2].Number==3 &&
              (game.Players[2].Position-new Point(18.4f,7.6f)).Length<.001f &&
              (game.Ball-new Point(9.58f,11.6f)).Length<.001f &&
              (game.LastBall-game.Ball).Length==0 && game.Players[2].From.Tick==0 && game.Tick==0,
              "weekly percentage to metres, owner, shirt, first frame");
        game.Advance(Pitch.Step,new Controls(default,action:Kick.Pass));
        Check(game.Controlled==2 && game.Owner==-1 && game.Event==FormatEvent.Pass,"weekly call for a teammate's pass");

        bool rejected=true;
        foreach (var (before,after) in new (string,string)[] {
            ("\"schema\":1","\"schema\":2"),("\"schema\":1","\"schema\":1,\"schema\":1"),
            ("\"version\":21","\"version\":0"),("\"version\":21","\"version\":2147483648"),
            ("2027-01-04","2027-01-05"),("2027-01-04","2027-02-31"),("2027-01-04","2027-1-4"),
            ("midfielder","goalkeeper"),("\"size\":5","\"size\":6"),("\"size\":5","\"size\":7"),
            ("\"controlled\":2","\"controlled\":5"),("\"owner\":1,",""),("\"owner\":1","\"owner\":10"),
            ("\"owner\":1","\"owner\":1.0"),("\"owner\":1","\"owner\":01"),("\"owner\":1","\"owner\":null"),
            ("\"x\":4,","\"x\":5,"),("\"x\":96,","\"x\":95,"),("\"y\":50","\"y\":56"),
            ("\"x\":23","\"x\":3"),("\"x\":23","\"x\":97"),("\"x\":23","\"y\":23"),
            ("\"x\":23,\"y\":58","\"x\":44,\"y\":38"),("Το κενό","<b>"),("Το κενό","\\u003c"),
            ("Το κενό","\\u0001"),("Το κενό","\\ud800"),("Το κενό","\\u202e"),("Το κενό","\\n"),
            (scene.Title,"   "),(scene.Title,new string('T',97)),(scene.Objective,new string('A',241))
        })
            rejected &= fixture.Contains(before) && Read(fixture.Replace(before,after))==null;
        Check(rejected && Read(fixture+"{}")==null && Read(fixture.Substring(0,200))==null &&
            WeeklyScene.Decode(new byte[]{255,0},2)==null && Read(fixture+new string(' ',4096))==null,
            "weekly strict schema, role, owner, pitch, spacing, text, Monday, bytes");
        Check(Read(fixture.Replace("\"x\":23,\"y\":58","\"y\":43,\"x\":46")
            .Replace("Το κενό","\\u03a4ο κενό").Replace("21,","2147483647,"))?.Version==int.MaxValue,
            "weekly reversed coordinate properties, one metre, escaped Greek and max version");
        var input=new WeeklyLoad();
        var invalid=new SceneResponse { Body=fixture };
        input.Enter('Q'); input.Enter('a'); input.Back();
        Check(input.Count==0 && input.Submit(default,invalid).GetAwaiter().GetResult()==null &&
            invalid.Calls==0,"weekly incomplete code never sent");
        void TypeCode() { foreach (char c in "abcd-ef01 2345-6789") input.Enter(c); }
        input.Enter('A');
        Check(!input.Paste(null) && !input.Paste("ABCD<script>EF0123456789") &&
            !input.Paste("ABCDEF01234567890") && !input.Paste("ABCDEF012345678") && input.Count==1 &&
            input.Paste("abcd-ef01 2345-6789") && input.Ready,"weekly strict explicit paste, no partial replacement");
        using (var handler=WeeklyLoad.Handler())
            Check(!handler.AllowAutoRedirect && !handler.UseCookies && !handler.UseDefaultCredentials,
                  "weekly no redirects, cookies or credentials");
        var fake=new SceneResponse { Body=fixture };
        var accepted=input.Submit(default,fake).GetAwaiter().GetResult();
        Check(accepted?.Title==scene.Title && fake.Valid && fake.Calls==1 && input.Count==0 &&
            input.Submit(default,fake).GetAwaiter().GetResult()==null && fake.Calls==1,
            "weekly one explicit HTTPS POST, normalization and no replay");
        bool denied=true;
        foreach (var error in new [] {
            new SceneResponse { Body=fixture,Status=HttpStatusCode.Redirect },
            new SceneResponse { Body=fixture,Status=HttpStatusCode.Forbidden },
            new SceneResponse { Body=fixture,Mime="text/plain" },
            new SceneResponse { Body=fixture+new string(' ',4096) },
            new SceneResponse { Body="{}" }
        })
        {
            TypeCode();
            denied &= input.Submit(default,error).GetAwaiter().GetResult()==null && input.Count==0 && error.Calls==1;
        }
        TypeCode();
        Check(denied && input.Submit(new CancellationToken(true),new SceneResponse { Body=fixture })
            .GetAwaiter().GetResult()==null && input.Count==0,"weekly rejection and cancellation always clear the input");

        foreach (var (size,backs,mids) in new[] { (5,1,2), (7,2,3), (9,3,3), (11,4,3) })
        {
            var players=new object[2*size];
            for (int i=0;i<players.Length;i++)
            {
                int local=i%size;
                players[i]=new { x=i<size ? 4+8*local : 96-8*local, y=local==0 ? 50 : i<size ? 24 : 76 };
            }
            WeeklyScene Start(int controlled,int owner)
            {
                string position=controlled==0 ? "goalkeeper" : controlled<=backs ? "defender" :
                    controlled<=backs+mids ? "midfielder" : "forward";
                return Read(JsonSerializer.Serialize(new { schema=1,version=1,week_start="2027-01-04",
                    position,title=scene.Title,objective=scene.Objective,size,controlled,owner,players }));
            }
            bool valid=true;
            for (int slot=0;slot<size;slot++)
            {
                var layout=Start(slot,2*size-1-slot);
                var controlled=new FormatGame(layout);
                valid &= controlled.Players[slot].Role==layout.Role && controlled.Controlled==slot &&
                    controlled.Owner==2*size-1-slot && controlled.Players[slot].Number==slot+1;
                for (int i=0;i<players.Length;i++)
                    valid &= (controlled.Players[i].Previous-layout.At(i)).Length==0;
            }
            Check(valid,size+" weekly roles, side and placement for every learner slot");
            var keeper=new FormatGame(Start(0,0));
            float centre=keeper.Field.Centre.Y;
            for (int i=0;i<30;i++) keeper.Advance(Pitch.Step,new Controls(new Point(0,-1)));
            Check(keeper.Controlled==0 && keeper.Owner==0 && keeper.Players[0].Position.Y<centre-1 &&
                keeper.Players[0].Position.Y>=centre-keeper.Field.GoalWidth*.5f-.66f,
                size+" learner keeper moves between posts and retains possession");
            keeper.Advance(Pitch.Step,new Controls(default,action:Kick.Pass,receiver:2));
            Check(keeper.Event==FormatEvent.Pass && keeper.Controlled==0 && keeper.Owner<0,
                size+" learner keeper releases manually and remains selected");
            // Start the blue striker in shooting range. Move into the line
            // of the shot, then let the same attempt through on the other side.
            object prior=players[2*size-1];
            players[2*size-1]=new { x=4+(int)(750/keeper.Field.Length),y=50 };
            var shot=Start(0,2*size-1);
            players[2*size-1]=prior;
            var save=new FormatGame(shot);
            for (int i=0;i<20 && save.Owner!=0;i++)
            {
                var goal=save.Field.Centre.Y+save.Field.GoalWidth*.37f;
                var gloves=save.Players[0].Position;
                float intercept=goal+(save.Ball.Y-goal)*gloves.X/Math.Max(.1f,save.Ball.X);
                save.Advance(Pitch.Step,new Controls(new Point(0,Math.Clamp((intercept-gloves.Y)/.21f,-1,1))));
            }
            Check(save.Owner==0 && save.Event==FormatEvent.Save && save.Controlled==0 && save.Away==0,
                size+" learner keeper intercepts the live CPU shot");
            save.Advance(Pitch.Step,new Controls(default,action:Kick.Cross));
            Check(save.Event==FormatEvent.Cross && save.Owner<0 && save.Controlled==0,
                size+" learner can distribute after an actual save");
            var miss=new FormatGame(shot);
            for (int i=0;i<30 && miss.Event!=FormatEvent.Goal;i++)
                miss.Advance(Pitch.Step,new Controls(new Point(0,-1)));
            for (int i=0;i<30;i++) miss.Advance(Pitch.Step,default);
            Check(miss.Away==1 && miss.Controlled==0 && miss.Event==FormatEvent.KickOff &&
                new FormatGame(shot).Owner==2*size-1,size+" learner misses on wrong side, keeps role after goal");
            var trial=new FormatGame(Start(backs+1,1));
            bool stayed=true;
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<20*FormatGame.Duration;i++)
            {
                trial.Advance(Pitch.Step,default);
                stayed &= trial.Controlled==backs+1;
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Check(stayed && trial.Finished && trial.Possession>0 && trial.Possession<100 && allocated==0,
                size+" weekly teammate AI, locked role and no allocations during play");
        }
    }
}
