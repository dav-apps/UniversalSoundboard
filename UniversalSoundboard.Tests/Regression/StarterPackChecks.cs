using System.Xml.Linq;
using UniversalSoundboard.Models;

internal static class StarterPackChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var culture in new[] { "de-DE", "en-US" })
        {
            var resources = XDocument.Load(Path.Combine(AppContext.BaseDirectory, culture + ".resw"))
                .Root.Elements("data").ToDictionary(e => e.Attribute("name").Value, e => e.Element("value").Value);
            var packs = StarterPack.Create(key => resources[key]);
            check(packs.Length == 5 && packs.Select(p => p.Id).Distinct().Count() == 5, "distinct starter packs");
            check(packs.All(p => p.Tracks.Count == 10 && p.Subtitle.Contains("10") && p.Title.Length > 0),
                "pack labels reflect actual track counts");
            var tracks = packs.SelectMany(p => p.Tracks).ToList();
            check(tracks.Select(t => t.Id).Distinct().Count() == 50 && tracks.All(t => t.Title.Length > 0),
                "unique catalog IDs and localized titles");
            check(tracks.All(t => t.Source.AbsoluteUri ==
                $"https://freesound.org/people/{t.Creator}/sounds/{t.Id.Split(':')[1]}/"),
                "pack sources credit the correct Freesound entry");
        }
        check(StarterPack.CategoryName("Gaming", new[] { "gaming", "Gaming (2)" }) == "Gaming (3)",
            "avoid colliding with existing user categories");
        check(StarterPack.CategoryName("Gaming", Array.Empty<string>()) == "Gaming", "use available category title");
    }
}
