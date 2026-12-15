using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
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

    /// <summary>A GitHub release: its tag and where to get it.</summary>
    public sealed class ReleaseInfo
    {
        public string Tag = "", PageUrl = "", ExeUrl = "", ShaUrl = "";
        public string VersionText { get { return (Tag ?? "").TrimStart('v', 'V'); } }
    }

    /// <summary>Checks GitHub for a newer release and installs it in place (download, verify the SHA-256, swap, restart).</summary>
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

        /// <summary>Reads GitHub's "latest release" JSON (pure, for tests).</summary>
        public static ReleaseInfo ParseRelease(string json)
        {
            var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            object tag, url, assets;
            if (d == null || !d.TryGetValue("tag_name", out tag) || tag == null) return null;
            var r = new ReleaseInfo { Tag = Convert.ToString(tag), PageUrl = d.TryGetValue("html_url", out url) && url != null ? Convert.ToString(url) : Project.ReleasesUrl };
            if (d.TryGetValue("assets", out assets) && assets is System.Collections.IEnumerable)
                foreach (var a in (System.Collections.IEnumerable)assets)
                {
                    var ad = a as IDictionary<string, object>;
                    object name, dl;
                    if (ad == null || !ad.TryGetValue("name", out name) || !ad.TryGetValue("browser_download_url", out dl) || dl == null) continue;
                    string n = Convert.ToString(name), u = Convert.ToString(dl);
                    if (!u.StartsWith("https://github.com/" + Project.Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase)) continue;   // only this project's files
                    if (string.Equals(n, "TicketWatch.exe", StringComparison.OrdinalIgnoreCase)) r.ExeUrl = u;
                    else if (string.Equals(n, "TicketWatch.exe.sha256", StringComparison.OrdinalIgnoreCase)) r.ShaUrl = u;
                }
            return r;
        }

        /// <summary>"3f9a...e2  TicketWatch.exe" -> the 64-character hash, lower case, or null.</summary>
        public static string ParseSha256File(string text)
        {
            var m = Regex.Match(text ?? "", @"\b([0-9a-fA-F]{64})\b");
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        static WebClient Client()
        {
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "TicketWatch/" + App.Version;
            return wc;
        }

        /// <summary>The latest release, or null on any problem.</summary>
        public static async Task<ReleaseInfo> LatestAsync()
        {
            if (!Project.HasRepo) return null;
            try
            {
                using (var wc = Client())
                {
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    return ParseRelease(await wc.DownloadStringTaskAsync(new Uri("https://api.github.com/repos/" + Project.Repo + "/releases/latest")));
                }
            }
            catch (Exception ex) { Log.Write("Update check failed: " + ex.Message); }
            return null;
        }

        /// <summary>Downloads the release's exe, checks it against the release's SHA-256 file and its version number,
        /// and returns the downloaded file's path. Throws with a plain-English reason if anything doesn't match.</summary>
        public static async Task<string> DownloadAsync(ReleaseInfo r)
        {
            if (string.IsNullOrEmpty(r.ExeUrl) || string.IsNullOrEmpty(r.ShaUrl))
                throw new InvalidOperationException(L.T("this release doesn't include TicketWatch.exe and its checksum file"));
            string dir = Path.Combine(Paths.LocalDir, "update");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "TicketWatch-" + Regex.Replace(r.VersionText, @"[^0-9.]", "") + ".exe");
            string expected;
            using (var wc = Client()) expected = ParseSha256File(await wc.DownloadStringTaskAsync(new Uri(r.ShaUrl)));
            if (expected == null) throw new InvalidOperationException(L.T("the release's checksum file couldn't be read"));
            using (var wc = Client()) await wc.DownloadFileTaskAsync(new Uri(r.ExeUrl), file);
            string actual = Sha256Of(file);
            if (actual != expected)
            {
                try { File.Delete(file); } catch { }
                throw new InvalidOperationException(L.T("the download didn't match the release's checksum, so it wasn't used"));
            }
            Version v;
            try { v = AssemblyName.GetAssemblyName(file).Version; }
            catch { File.Delete(file); throw new InvalidOperationException(L.T("the download isn't a TicketWatch program")); }
            var want = Parse(r.Tag);
            if (want != null && new Version(v.Major, v.Minor, Math.Max(0, v.Build)) != want)
            {
                File.Delete(file);
                throw new InvalidOperationException(L.F("the download's version ({0}) doesn't match the release ({1})", v.ToString(3), want.ToString(3)));
            }
            Log.Write("Downloaded update " + r.VersionText + " (SHA-256 verified).");
            return file;
        }

        public static string Sha256Of(string file)
        {
            using (var sha = SHA256.Create())
            using (var s = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Swaps the running exe for the new one: Windows lets a running program's file be renamed, so the old one
        /// becomes TicketWatch.exe.old (deleted on next start) and the new one takes its name.</summary>
        public static void SwapIn(string newExe, string target)
        {
            string old = target + ".old";
            try { if (File.Exists(old)) File.Delete(old); } catch { }
            File.Move(target, old);
            try { File.Copy(newExe, target, false); }
            catch { File.Move(old, target); throw; }   // put the old one back
            try { File.Delete(newExe); } catch { }
        }

        /// <summary>Removes the previous version left behind by an update.</summary>
        public static void CleanUp()
        {
            try { string old = Paths.ExePath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
            try { var d = Path.Combine(Paths.LocalDir, "update"); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }
    }
}
