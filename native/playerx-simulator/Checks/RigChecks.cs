using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static FootballerData ReadMesh(string id)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Footballer", id + ".json"));
        return JsonSerializer.Deserialize<FootballerData>(json, new JsonSerializerOptions { IncludeFields = true });
    }

    static void VerifyRig()
    {
        var near = ReadMesh("player-mesh");
        var far = ReadMesh("player-mesh-low");
        foreach (var data in new[] { near, far })
        {
            var model = new FootballerData.Decoded(data);
            Check(model.Triangles.Length == data.triangleCount * 3 && model.Surface.Distinct().Count() == 10,
                  "weighted kit, face and boots on " + data.triangleCount + " triangles");
        }
        Check(near.bones.Length == 14 && near.bones.Select((x, i) => x.parent == far.bones[i].parent &&
              x.position.SequenceEqual(far.bones[i].position)).All(match => match), "identical bind pose for both detail levels");
        var malformed = ReadMesh("player-mesh-low");
        malformed.bones[2].parent = 2;
        bool rejected = false;
        try { _ = new FootballerData.Decoded(malformed); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "reject a cyclic skeleton");

        var session = new Session();
        var pose = new PlayerPose();
        bool finite = true;
        float knee = 0, nearest = 10, furthest = 0;
        bool oppositeArm = false;
        for (int step = 0; step < 36; step++)
        {
            session.Advance(Pitch.Step, new Controls(new Point(1, -.25f), true));
            if (session.Live.Velocity(0).Length > 6 && !session.Live.Finished)
            {
                float gap = (session.Live.Ball - session.Live.Position(0)).Length;
                nearest = Math.Min(nearest, gap);
                furthest = Math.Max(furthest, gap);
                pose.Outfield(session.From, session.To, 1, 0);
                if (MathF.Cos(session.Live.Phase(0)) > .90f && pose.Local[8].X < pose.Local[11].X)
                    oppositeArm |= pose.Local[2].X > pose.Local[5].X;
            }
            for (int i = 0; i < Pitch.Count; i++)
            for (int j = 0; j < 5; j++)
            {
                pose.Outfield(session.From, session.To, j * .25f, i);
                finite &= float.IsFinite(pose.Yaw + pose.Drop) &&
                          pose.Local.All(x => float.IsFinite(x.X + x.Y + x.Z));
                if (i == 0) knee = Math.Max(knee, pose.Local[9].X);
            }
        }
        Check(finite && knee > 50, "finite joint interpolation and sprint recovery");
        Check(oppositeArm, "opposite arm drives forward as the lead leg plants");
        Check(furthest - nearest > .18f && nearest > .34f && furthest < .74f, "sprint touches vary with the stride");
        session = new Session();
        session.Advance(Pitch.Step, new Controls(default, action: Kick.Shot, aim: -1.75f));
        pose.Outfield(session.From, session.To, 1, 0);
        Check(pose.Local[11].X < pose.Local[8].X, "striking leg leads the planted leg");
        for (int i = 0; i < 40 && session.Live.Flying; i++) Run(session,1);
        Run(session,1);
        pose.InGoal(KeeperPose.Sample(session.From,session.To,session.Blend));
        var live = (PlayerPose.Rotation[])pose.Local.Clone();
        float bank = pose.Bank;
        Check(bank + live[0].Z < -30 && live[3].X <= 0 && live[6].X <= 0, "keeper leans into the catch");
        session.ToggleReplay();
        Run(session, 2 * session.Live.Tick);
        pose.InGoal(KeeperPose.Sample(session.From,session.To,session.Blend));
        Check(bank == pose.Bank && pose.Local.SequenceEqual(live), "recorded dive reproduces the same joints");
    }
}
