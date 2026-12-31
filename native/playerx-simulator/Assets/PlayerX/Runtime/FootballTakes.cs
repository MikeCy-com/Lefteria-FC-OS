using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Frozen per view. Replays always sample the same take as the live kick.
    // No motion files, Editor state or import code are read in player builds.
    internal sealed class FootballTakes
    {
        internal sealed class Take
        {
            internal readonly string Source;
            internal readonly CapturedMotion.Pose[] Samples;

            internal Take(string source, CapturedMotion.Pose[] samples)
            {
                Source = source;
                Samples = samples;
            }
        }

        private readonly Take pass, cross, shot;

        internal FootballTakes(Take pass, Take cross, Take shot)
        {
            this.pass = pass;
            this.cross = cross;
            this.shot = shot;
        }

        internal Take For(Moment action) => action == Moment.Pass ? pass : action == Moment.Cross ? cross :
                                           action == Moment.Shot ? shot : null;

        internal string Source(Moment action) => For(action)?.Source ??
            (action == Moment.Pass ? "CMU 10_05" : action == Moment.Cross ? "CMU 11_01" :
             action == Moment.Shot ? "CMU 10_03" : "Built-in locomotion");
    }
}
