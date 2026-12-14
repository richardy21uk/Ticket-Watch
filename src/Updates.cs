using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TicketWatch
{
    /// <summary>Where the project lives. Set Repo to "owner/name" when the GitHub repository exists;
    /// while it says OWNER, the update check and "open GitHub issue" links stay hidden.</summary>
    public static class Project
    {
        public const string Repo = "richardy21uk/Ticket-Watch";
        public static bool HasRepo { get { return !Repo.StartsWith("OWNER/", StringComparison.Ordinal); } }
        public static string Url { get { return "https://github.com/" + Repo; } }
        public static string NewIssueUrl { get { return Url + "/issues/new?template=detection-problem.md&title=" + Uri.EscapeDataString("Detection problem: "); } }
        public static string ReleasesUrl { get { return Url + "/releases/latest"; } }
    }

    /// <summary>Opt-in check of the latest GitHub release (off by default). One small HTTPS request, at most once a day.</summary>
    public static class Updates
    {
        /// <summary>"v3.2" / "3.2.0" / "TicketWatch 3.2" -> Version, or null.</summary>
        public static Version Parse(string tag)
        {
            var m = Regex.Match(tag ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!m.Success) return null;
            return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
        }

        public static bool IsNewer(string latestTag, Version current)
        {
            var v = Parse(latestTag);
            if (v == null || current == null) return false;
            var cur = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
            return v > cur;
        }

        /// <summary>Returns (tag, page url) of the latest release, or null on any problem.</summary>
        public static async Task<KeyValuePair<string, string>?> LatestAsync()
        {
            if (!Project.HasRepo) return null;
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "TicketWatch/" + App.Version;
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    string json = await wc.DownloadStringTaskAsync(new Uri("https://api.github.com/repos/" + Project.Repo + "/releases/latest"));
                    var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                    object tag, url;
                    if (d != null && d.TryGetValue("tag_name", out tag) && tag != null)
                        return new KeyValuePair<string, string>(Convert.ToString(tag), d.TryGetValue("html_url", out url) && url != null ? Convert.ToString(url) : Project.ReleasesUrl);
                }
            }
            catch (Exception ex) { Log.Write("Update check failed: " + ex.Message); }
            return null;
        }
    }
}
