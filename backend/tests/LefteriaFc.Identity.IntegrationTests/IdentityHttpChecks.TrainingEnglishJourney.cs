using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private Task TrainingEnglishAcademyJourneyAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,academyEnglish:true);
    private static string EnglishLessonBody(int week)=>$"Synthetic English review, week {week}";
    private static string EnglishQuizPrompt(int week)=>$"Synthetic reviewed English week {week} question ";

    private static async Task VerifyEnglishAcademyJourneyAsync(Guid learner,Func<object,int,int,Task<JsonElement>> deliver,
        Func<int,string,Task<Guid>> approve,Func<Guid,Guid,int,Task> age,Func<Task<string>> snapshotWeekOne,Func<Task> revoke)
    {
        Task<JsonElement> Send(object operation,int http=200)=>deliver(operation,http,2);
        static void Status(JsonElement response,string expected)=>Check.Equal(expected,response.GetProperty("status").GetString(),"English journey status differs.");
        static void NoMaterial(JsonElement response,bool error=false)=>Check.True(response.EnumerateObject().Select(p=>p.Name)
            .ToHashSet().SetEquals(error?new[]{"detail","code"}:new[]{"status"}),"Unavailable locale or session disclosed content.");
        static void Lesson(JsonElement response,int week,Guid revision)
        {
            Status(response,"released");
            var lesson=response.GetProperty("lesson");
            Check.True(response.GetProperty("locale").GetString()=="en"&&response.GetProperty("unit_number").GetInt32()==week
                &&lesson.GetProperty("revision_id").GetGuid()==revision&&lesson.GetProperty("body").GetString()==EnglishLessonBody(week),
                "Did not use exact approved English lesson.");
        }
        static void SameAssignment(JsonElement expected,JsonElement actual)
        {
            foreach(var key in new[]{"assignment_id","unit_version_id","released_at","locale"})
                Check.True(JsonElement.DeepEquals(expected.GetProperty(key),actual.GetProperty(key)),
                    "Read or retry changed English assignment/version/clock/locale.");
        }

        var firstRevision=await approve(1,"en");
        var first=await Send(new{operation="release",locale="en"});
        Lesson(first,1,firstRevision);SameAssignment(first,await Send(new{operation="release",locale="en"}));
        var assignmentId=first.GetProperty("assignment_id").GetGuid();
        var unitVersionId=first.GetProperty("unit_version_id").GetGuid();
        var assessment=new{operation="assessment",assignmentId,unitVersionId};
        var advance=new{operation="advance",assignmentId,unitVersionId};
        await age(assignmentId,learner,95);
        Lesson(await Send(new{operation="complete",assignmentId,unitVersionId}),1,firstRevision);
        var locked=await Send(assessment);Status(locked,"locked");NoMaterial(locked);
        await age(assignmentId,learner,97);
        var ready=await Send(assessment);Status(ready,"ready");
        Check.Equal(assignmentId,ready.GetProperty("assignment_id").GetGuid(),"Wrong quiz assignment.");
        Check.Equal(unitVersionId,ready.GetProperty("unit_version_id").GetGuid(),"Wrong quiz version.");
        var questions=ready.GetProperty("questions");
        Check.Equal(3,questions.GetArrayLength(),"Wrong quiz question count.");
        var answers=questions.EnumerateArray().Select((q,i)=>{
            Check.True(q.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"id","sequence","prompt","choices"})
                &&q.GetProperty("prompt").GetString()==EnglishQuizPrompt(1)+(i+1),"Wrong English question or answer-key leak.");
            return new{questionId=q.GetProperty("id").GetGuid(),selectedIndex=i==0?0:1};
        }).ToArray();
        var submission=new{operation="submit",assignmentId,unitVersionId,answers};
        var grade=await Send(submission);Status(grade,"assessed");
        Check.Equal(1,grade.GetProperty("score").GetInt32(),"Wrong English grade.");
        Check.Equal(3,grade.GetProperty("total").GetInt32(),"Wrong English total.");
        Check.True(JsonElement.DeepEquals(grade,await Send(submission)),"Quiz retry changed original grade.");

        // Legacy quizzes are unique by owner/week/position; both independently
        // approved W2 unit revisions pin that quiz without testing quiz authoring.
        await approve(2,"el");
        await age(assignmentId,learner,169);
        var historical=await snapshotWeekOne();
        var missing=await Send(advance);Status(missing,"no_approved_next_unit");NoMaterial(missing);
        NoMaterial(await Send(new{operation="release",locale="el"},422),error:true);
        var stillFirst=await Send(new{operation="read"});Lesson(stillFirst,1,firstRevision);
        Check.Equal(assignmentId,stillFirst.GetProperty("assignment_id").GetGuid(),"Locale change reset assignment.");
        Check.Equal(grade.GetProperty("submitted_at").GetString(),stillFirst.GetProperty("assessment").GetProperty("submitted_at").GetString(),
            "Locale change reset grade time.");
        Check.Equal(historical,await snapshotWeekOne(),"Wrong locale or missing successor changed evidence.");

        var englishSecond=await approve(2,"en");var second=await Send(advance);Lesson(second,2,englishSecond);
        Check.True(second.GetProperty("assignment_id").GetGuid()!=assignmentId
            &&second.GetProperty("unit_version_id").GetGuid()!=unitVersionId&&second.GetProperty("assessment").ValueKind==JsonValueKind.Null,
            "Successor inherited history.");
        SameAssignment(second,await Send(advance));SameAssignment(second,await Send(new{operation="read"}));
        Check.Equal(historical,await snapshotWeekOne(),"English successor changed original history.");
        await revoke();NoMaterial(await Send(new{operation="read"},403),error:true);
        Check.Equal(historical,await snapshotWeekOne(),"Denied read changed history.");
    }
}
