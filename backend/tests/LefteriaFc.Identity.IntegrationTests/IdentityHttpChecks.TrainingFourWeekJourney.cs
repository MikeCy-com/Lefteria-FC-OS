using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyFourWeekJourneyAsync(
        string audience,JsonElement enrollment,Func<object,int,int,Task<JsonElement>> deliver,Func<Task<JsonElement>> readEnrollment,
        Func<Guid,Guid,int,int,Task> age,Func<int,Task<string>> snapshotThrough,Func<Task> revoke)
    {
        const int noticeVersion=2;
        var learner=enrollment.GetProperty("learner_id").GetGuid();
        var checkpoints=new Dictionary<int,string>();
        var assignmentIds=new HashSet<Guid>();
        var unitVersions=new HashSet<Guid>();

        Task<JsonElement> Send(object request,int http=200)=>deliver(request,http,noticeVersion);
        void Status(JsonElement response,string expected,int week,string phase)
            =>Check.Equal(expected,response.GetProperty("status").GetString(),$"{audience} week {week}: {phase} status.");
        void Assignment(JsonElement response,JsonElement issued,int week,string phase)
        {
            Status(response,"released",week,phase);
            Check.True(response.GetProperty("unit_number").GetInt32()==week&&
                response.GetProperty("assignment_id").GetGuid()==issued.GetProperty("assignment_id").GetGuid()&&
                response.GetProperty("unit_version_id").GetGuid()==issued.GetProperty("unit_version_id").GetGuid()&&
                response.GetProperty("released_at").GetString()==issued.GetProperty("released_at").GetString()&&
                response.GetProperty("locale").GetString()=="el",$"{audience} week {week}: {phase} changed the assignment.");
        }
        async Task History(int week,string phase)
        {
            foreach(var (through,expected) in checkpoints)
                Check.True(expected==await snapshotThrough(through),$"{audience} week {week}: {phase} changed historical evidence.");
            var current=await readEnrollment();
            Status(current,"enrolled",week,phase);
            Check.True(!current.GetProperty("created").GetBoolean()&&
                current.GetProperty("learner_id").GetGuid()==learner&&
                current.GetProperty("started_at").GetString()==enrollment.GetProperty("started_at").GetString()&&
                current.GetProperty("policy_version").GetInt32()==enrollment.GetProperty("policy_version").GetInt32()&&
                current.GetProperty("age_band").GetString()==enrollment.GetProperty("age_band").GetString()&&
                current.GetProperty("verified_position").GetString()==enrollment.GetProperty("verified_position").GetString()&&
                !current.GetProperty("classification_changed").GetBoolean(),$"{audience} week {week}: {phase} changed enrollment.");
        }

        checkpoints.Add(0,await snapshotThrough(0));
        Status(await Send(new{operation="read"}),"not_released",1,"before first release");
        var issued=await Send(new{operation="release",locale="el"});
        for(var week=1;week<=4;week++)
        {
            Status(issued,"released",week,"issue");
            Assignment(issued,issued,week,"issue");
            var assignmentId=issued.GetProperty("assignment_id").GetGuid();
            var unitVersionId=issued.GetProperty("unit_version_id").GetGuid();
            Check.True(assignmentIds.Add(assignmentId)&&unitVersions.Add(unitVersionId),
                $"{audience} week {week}: issue reused prior week.");
            Check.True(issued.GetProperty("lesson").GetProperty("body").ValueKind==JsonValueKind.String&&
                issued.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.Null&&
                issued.GetProperty("assessment").ValueKind==JsonValueKind.Null&&
                !issued.GetProperty("clock").GetProperty("quiz_ready").GetBoolean()&&
                !issued.GetProperty("clock").GetProperty("next_ready").GetBoolean(),
                $"{audience} week {week}: fresh lesson inherited past progress or clocks.");
            Assignment(await Send(new{operation="read"}),issued,week,"resume");
            Assignment(await Send(new{operation="release",locale="el"}),issued,week,"release retry");
            await History(week,"on release");

            var advance=new{operation="advance",assignmentId,unitVersionId};
            var assessment=new{operation="assessment",assignmentId,unitVersionId};
            await age(assignmentId,learner,week,169);
            Status(await Send(assessment),"locked",week,"Day 7 without lesson");
            Status(await Send(advance),"locked",week,"Day 7 without work");
            await age(assignmentId,learner,week,95);
            var complete=new{operation="complete",assignmentId,unitVersionId};
            var completed=await Send(complete);
            Status(completed,"released",week,"lesson complete");
            var completedAt=completed.GetProperty("lesson_completed_at").GetString();
            Check.True(!string.IsNullOrEmpty(completedAt)&&completedAt==(await Send(complete))
                .GetProperty("lesson_completed_at").GetString(),$"{audience} week {week}: completion was not stable.");
            var locked=await Send(assessment);
            Status(locked,"locked",week,"before Day 4");
            Check.True(!locked.TryGetProperty("questions",out _),$"{audience} week {week}: early assessment leaked questions.");

            await age(assignmentId,learner,week,169);
            Status(await Send(advance),"locked",week,"Day 7 without submitted assessment");
            await age(assignmentId,learner,week,97);
            var ready=await Send(assessment);
            Status(ready,"ready",week,"Day 4 with completed lesson");
            var questions=ready.GetProperty("questions");
            Check.Equal(3,questions.GetArrayLength(),$"{audience} week {week}: unexpected question count.");
            Check.True(ready.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(
                    new[]{"status","assignment_id","unit_version_id","questions"})&&
                questions.EnumerateArray().All(q=>q.EnumerateObject().Select(p=>p.Name).ToHashSet()
                    .SetEquals(new[]{"id","sequence","prompt","choices"})),
                $"{audience} week {week}: assessment exposed extra fields or answer keys.");
            var answers=questions.EnumerateArray().Select((question,index)=>
                new{questionId=question.GetProperty("id").GetGuid(),selectedIndex=index==0?0:1}).ToArray();
            var submitted=await Send(new{operation="submit",assignmentId,unitVersionId,answers});
            Status(submitted,"assessed",week,"submit");
            Check.True(submitted.GetProperty("score").GetInt32()==1&&submitted.GetProperty("total").GetInt32()==3&&
                submitted.GetProperty("submitted_at").ValueKind==JsonValueKind.String,
                $"{audience} week {week}: trusted grade incorrect.");
            var gradeRetry=await Send(new{operation="submit",assignmentId,unitVersionId,answers=answers.Reverse().ToArray()});
            Check.True(JsonElement.DeepEquals(submitted,gradeRetry),$"{audience} week {week}: assessment retry changed evidence.");

            await age(assignmentId,learner,week,167);
            Status(await Send(advance),"locked",week,"before Day 7 with submitted assessment");
            await age(assignmentId,learner,week,169);
            await History(week,"before successor");
            checkpoints.Add(week,await snapshotThrough(week));
            var actualRelease=DateTimeOffset.UtcNow;
            var next=await Send(advance);
            if(week==4)
            {
                Status(next,"no_approved_next_unit",week,"no approved fifth week");
                Status(await Send(advance),"no_approved_next_unit",week,"no fifth-week retry");
                var final=await Send(new{operation="read"});
                Status(final,"released",week,"finished journey resume");
                Check.Equal(4,final.GetProperty("unit_number").GetInt32(),
                    $"{audience} week 4: final read skipped past the last approved week.");
            }
            else
            {
                Assignment(next,next,week+1,"advance");
                Check.True((next.GetProperty("released_at").GetDateTimeOffset()-actualRelease).Duration()<TimeSpan.FromSeconds(20),
                    $"{audience} week {week}: successor clock was not anchored to actual release.");
                Assignment(await Send(advance),next,week+1,"advance retry");
                Assignment(await Send(new{operation="read"}),next,week+1,"successor resume");
                issued=next;
            }
            await History(week,"after successor");
        }
        await revoke();
        var denied=await Send(new{operation="read"},403);
        Check.True(denied.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"detail","code"}),
            $"{audience} week 4: revoked response leaked learning content.");
        Check.True(checkpoints[4]==await snapshotThrough(4),$"{audience} week 4: denied read changed historical evidence.");
    }
}
