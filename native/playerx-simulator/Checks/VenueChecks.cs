using System;
using System.IO;
using PlayerX.Simulation;

internal static partial class Program
{
    static void VenueChecks()
    {
        byte[] source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ModernStand.bytes"));
        int triangles = 0, mask = 0;
        VenueData.Read(source, (sector, roof, xyz, rgb) =>
        {
            mask |= 1 << (sector + (roof ? 8 : 0));
            triangles += xyz.Length / 6;
            if (xyz.Length / 3 >= 65536 || rgb.Length * 4 != xyz.Length)
                throw new InvalidDataException("Stadium index or colour count");
        });
        Check(source.Length < 150000 && mask == 65535 && triangles > 70000 && triangles < 90000,
            "Installed stadium includes eight stands and canopies in the native budget");
        foreach (float length in new[] {40f, 45f, 60f, 105f})
        {
            float extent = length / 2 + 5.54f;
            float q = Math.Clamp(length / 105, .6f, 1);
            Check(Math.Abs(VenueData.Span(5804, 58.04f, extent, q) - extent) < .001f &&
                Math.Abs(VenueData.Span(-5804, 58.04f, extent, q) + extent) < .001f,
                "The stand clears each goal at " + length + " m");
        }
        var first = new StadiumCard { text = "ΑΚΑΔΗΜΙΑ", theme = "gold" };
        var second = new StadiumCard { text = "PLAYERX", theme = "white" };
        var feed = new StadiumFeed { version = 1, seconds = 4, ttl = 45, effect = "slide", cards = new[] { first, second } };
        var ribbon = new SignRotation();
        ribbon.Replace(feed, 0);
        for (int i = 0; i < 31; i++) ribbon.Advance(i / 8.0, .125f);
        Check(ribbon.Card == first && ribbon.Transition > 0, "Sign enters transition before the slot changes");
        ribbon.Replace(feed, 4);
        ribbon.Advance(4, .125f);
        Check(ribbon.Card == second, "An unchanged publication preserves the rotation phase");
        ribbon.Advance(49, 0);
        Check(ribbon.Card != second && ribbon.Card.theme == "lime", "Expired boards clear on resume");
        feed.seconds = 3;
        Check(!feed.Valid(), "Reject flashing sign periods");
        feed.seconds = 8;
        first.text = "https://example.invalid/";
        Check(!feed.Valid(), "No tracking links on boards");
        first.text = "TEAM";
        feed.cards = Array.Empty<StadiumCard>();
        ribbon.Replace(feed, 55);
        Check(!feed.Valid() && ribbon.Card.theme == "lime", "Withdrawing signs restores the local rotation");
    }
}
