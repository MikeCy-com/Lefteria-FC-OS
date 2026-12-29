using PlayerX.Simulation;
using UnityEngine;
using Node = System.Numerics.Vector3;

namespace PlayerX.Practice
{
    // One dynamic mesh at the attacking end. Adjacent panels evaluate the
    // same boundary coordinates. Two rows of scratch storage cover all four.
    internal sealed class GoalMesh
    {
        private const int Across = GoalNet.Columns, High = GoalNet.Rows, Deep = GoalNet.Layers;
        private readonly Vector3[] row = new Vector3[Across + 1];

        public void Build(Geometry geometry, GoalNet net, float seconds)
        {
            Node left = new Node(Pitch.GoalLine, 0, GoalNet.Left);
            Node x = Node.UnitX * (GoalNet.Back - Pitch.GoalLine);
            Node y = Node.UnitY * Pitch.Crossbar;
            Node z = Node.UnitZ * Pitch.GoalWidth;
            Node ball = net.Ball(seconds);
            Panel(geometry, net, seconds, ball, left + x, z, y, Across, High);
            Panel(geometry, net, seconds, ball, left, x, y, Deep, High);
            Panel(geometry, net, seconds, ball, left + z, x, y, Deep, High);
            Panel(geometry, net, seconds, ball, left + y, z, x, Across, Deep);
        }

        private void Panel(Geometry geometry, GoalNet net, float seconds, Node ball, Node start,
                           Node width, Node height, int columns, int rows)
        {
            for (int j = 0; j <= rows; j++)
            for (int i = 0; i <= columns; i++)
            {
                Node point = start + width * (i / (float)columns) + height * (j / (float)rows);
                Node p = net.CordAt(point, ball, seconds);
                Vector3 world = new Vector3(p.X, p.Y, -p.Z);
                if (i > 0) geometry.Cord(row[i - 1], world);
                if (j > 0) geometry.Cord(row[i], world);
                row[i] = world;
            }
        }
    }
}
