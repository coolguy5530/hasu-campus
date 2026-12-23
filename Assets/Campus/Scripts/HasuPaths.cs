using System;
using System.IO;

namespace HasuCampus
{
    /// <summary>
    /// Where the campus walk finds what it shares with hasu-web-reader (github.com/coolguy5530/hasu-web-reader): its main
    /// checkout (HASU_WEB_READER, else ~/github/hasu-web-reader: the game dump, the bundle index, the asset store) and
    /// the campus walk's data (npcs.json and the per-player npcs-&lt;cid&gt;.json: HASU_CAMPUS_DATA, else this repo's own
    /// data/campus, made by tools/make_campus_npcs.py).
    /// </summary>
    public static class HasuPaths
    {
        public static string Checkout =>
            Environment.GetEnvironmentVariable("HASU_WEB_READER")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "github", "hasu-web-reader");

        public static string CampusData
        {
            get
            {
                foreach (var d in new[]
                {
                    Environment.GetEnvironmentVariable("HASU_CAMPUS_DATA"),
                    Path.Combine(UnityEngine.Application.dataPath, "..", "data", "campus"),
                    Path.Combine(Checkout, "public", "data", "campus"),
                })
                    if (!string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "npcs.json"))) return d;
                return Path.Combine(UnityEngine.Application.dataPath, "..", "data", "campus");
            }
        }
    }
}
