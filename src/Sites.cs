using System;
using System.Collections.Generic;
using System.Linq;

namespace TicketWatch
{
    /// <summary>
    /// A support site TicketWatch knows the starting page of. Detection itself is generic
    /// (status words / ticket numbers / a status the user points at), so any site works;
    /// a profile only adds a starting page and, where known, the site's ticket-number format.
    /// </summary>
    public sealed class SiteProfile
    {
        public string Key, Name, StartUrl, Hint;
        public string IdPattern;       // JS/.NET-compatible regex for the site's ticket numbers, or null
        public string[] Hosts = new string[0];
        /// <summary>Where the company's player support works from, per region, for the local-time clock.</summary>
        public SupportCentre[] Centres = new SupportCentre[0];

        /// <summary>The support centre for this page: by the address (eu./us. sites), else by the PC's time zone.</summary>
        public SupportCentre CentreFor(string url)
        {
            if (Centres.Length == 0) return null;
            string region = SupportCentre.RegionOf(url);
            return Centres.FirstOrDefault(c => c.Region == region) ?? Centres.FirstOrDefault(c => c.Region == "ALL") ?? Centres[0];
        }

        public bool Matches(Uri u)
        {
            if (u == null) return false;
            string h = u.Host.ToLowerInvariant();
            return Hosts.Any(x => h == x || h.EndsWith("." + x, StringComparison.Ordinal));
        }
    }

    /// <summary>A place a company's support team works from, with its time zone.</summary>
    public sealed class SupportCentre
    {
        public readonly string Region, Label, City;
        public readonly string[] Zone;   // { Windows id, IANA id, standard abbreviation, summer abbreviation }

        public static readonly string[] Pacific = { "Pacific Standard Time", "America/Los_Angeles", "PST", "PDT" };
        public static readonly string[] Central = { "Central Standard Time", "America/Chicago", "CST", "CDT" };
        public static readonly string[] Eastern = { "Eastern Standard Time", "America/New_York", "EST", "EDT" };
        public static readonly string[] Ireland = { "GMT Standard Time", "Europe/Dublin", "GMT", "IST" };
        public static readonly string[] UK = { "GMT Standard Time", "Europe/London", "GMT", "BST" };

        public SupportCentre(string region, string label, string city, string[] zone)
        {
            Region = region; Label = label; City = city; Zone = zone;
        }

        /// <summary>"EU" or "AM": from the support site's address (eu.support..., us.support...),
        /// otherwise from this PC's time zone (UTC-1..+5 = Europe, UTC-12..-2 = Americas).</summary>
        public static string RegionOf(string url)
        {
            Uri u;
            if (Uri.TryCreate(url ?? "", UriKind.Absolute, out u))
            {
                string h = u.Host.ToLowerInvariant(), path = u.AbsolutePath.ToLowerInvariant();
                if (h.StartsWith("eu.") || h.Contains(".eu.") || h.EndsWith(".eu") || h.Contains("-eu.")) return "EU";
                if (h.StartsWith("us.") || h.StartsWith("na.") || h.Contains(".us.") || h.Contains("-na.")) return "AM";
                if (System.Text.RegularExpressions.Regex.IsMatch(path, @"^/(en-gb|en-ie|de|de-de|fr|fr-fr|es-es|it|it-it|pl|pl-pl|nl|nl-nl|pt-pt|uk|gb|ie)(/|$)")) return "EU";
                if (System.Text.RegularExpressions.Regex.IsMatch(path, @"^/(en-us|en-ca|es-mx|pt-br|fr-ca|us|ca|mx|br)(/|$)")) return "AM";
            }
            double off = TimeZoneInfo.Local.BaseUtcOffset.TotalHours;
            return off >= -1.5 && off <= 5 ? "EU" : off <= -2 ? "AM" : "EU";
        }
    }

    public static class Sites
    {
        public static readonly List<SiteProfile> All = new List<SiteProfile>
        {
            new SiteProfile { Key = "blizzard", Name = "Blizzard / Battle.net", StartUrl = "https://support.blizzard.com/",
                Hint = "Log in, then click My tickets (top right).", IdPattern = "[A-Z]{2}\\d{6,}", Centres = new[] { new SupportCentre("EU", "EU customer service", "Cork, Ireland", SupportCentre.Ireland), new SupportCentre("AM", "Americas customer service", "Austin, TX", SupportCentre.Central) },
                Hosts = new[] { "blizzard.com", "battle.net" } },
            new SiteProfile { Key = "riot", Name = "Riot Games (League, VALORANT, TFT)", StartUrl = "https://support.riotgames.com/",
                Hint = "Sign in, then open My Tickets. Tickets are listed per game's support site.", Centres = new[] { new SupportCentre("EU", "EMEA HQ & player support", "Dublin, Ireland", SupportCentre.Ireland), new SupportCentre("AM", "HQ", "Los Angeles, CA", SupportCentre.Pacific) },
                Hosts = new[] { "riotgames.com" } },
            new SiteProfile { Key = "steam", Name = "Steam", StartUrl = "https://help.steampowered.com/",
                Hint = "Sign in, then open View my help requests.", Centres = new[] { new SupportCentre("ALL", "Valve HQ", "Bellevue, WA", SupportCentre.Pacific) },
                Hosts = new[] { "steampowered.com", "steamcommunity.com" } },
            new SiteProfile { Key = "epic", Name = "Epic Games (Fortnite, Epic Store)", StartUrl = "https://www.epicgames.com/help/en-US/",
                Hint = "Sign in, then click My requests (envelope icon, top right).", Centres = new[] { new SupportCentre("ALL", "HQ", "Cary, NC", SupportCentre.Eastern) },
                Hosts = new[] { "epicgames.com" } },
            new SiteProfile { Key = "ea", Name = "EA", StartUrl = "https://help.ea.com/en/my-cases/",
                Hint = "Sign in to see My cases.", Centres = new[] { new SupportCentre("EU", "European customer experience centre", "Galway, Ireland", SupportCentre.Ireland), new SupportCentre("AM", "customer experience centre", "Austin, TX", SupportCentre.Central) },
                Hosts = new[] { "ea.com" } },
            new SiteProfile { Key = "rockstar", Name = "Rockstar Games", StartUrl = "https://support.rockstargames.com/",
                Hint = "Sign in, open the menu (top left) > My Dashboard > Tickets.", Centres = new[] { new SupportCentre("ALL", "customer experience (HQ)", "New York, NY", SupportCentre.Eastern) },
                Hosts = new[] { "rockstargames.com" } },
            new SiteProfile { Key = "ubisoft", Name = "Ubisoft", StartUrl = "https://www.ubisoft.com/en-gb/help",
                Hint = "Sign in, then open your cases / support history.", Centres = new[] { new SupportCentre("EU", "EMEA customer relationship centre", "Newcastle, UK", SupportCentre.UK), new SupportCentre("AM", "customer relationship centre", "Cary, NC", SupportCentre.Eastern) },
                Hosts = new[] { "ubisoft.com" } },
            new SiteProfile { Key = "activision", Name = "Activision (Call of Duty)", StartUrl = "https://support.activision.com/",
                Hint = "Sign in, then open your cases or appeal status.", Centres = new[] { new SupportCentre("ALL", "player support", "El Segundo, CA", SupportCentre.Pacific) },
                Hosts = new[] { "activision.com" } },
            new SiteProfile { Key = "xbox", Name = "Xbox / Microsoft", StartUrl = "https://support.xbox.com/",
                Hint = "Sign in, then open your support requests.", Centres = new[] { new SupportCentre("ALL", "Microsoft HQ", "Redmond, WA", SupportCentre.Pacific) },
                Hosts = new[] { "xbox.com", "microsoft.com" } },
            new SiteProfile { Key = "bethesda", Name = "Bethesda", StartUrl = "https://help.bethesda.net/",
                Hint = "Sign in, then open My Tickets.", Centres = new[] { new SupportCentre("ALL", "HQ", "Rockville, MD", SupportCentre.Eastern) },
                Hosts = new[] { "bethesda.net" } },
            new SiteProfile { Key = "bungie", Name = "Bungie (Destiny)", StartUrl = "https://help.bungie.net/",
                Hint = "Sign in, then open your requests.", Centres = new[] { new SupportCentre("ALL", "HQ", "Bellevue, WA", SupportCentre.Pacific) },
                Hosts = new[] { "bungie.net" } },
            new SiteProfile { Key = "discord", Name = "Discord", StartUrl = "https://support.discord.com/hc/en-us/requests",
                Hint = "Sign in to see My activities / requests.", Centres = new[] { new SupportCentre("ALL", "HQ", "San Francisco, CA", SupportCentre.Pacific) },
                Hosts = new[] { "discord.com" } },
            new SiteProfile { Key = "jagex", Name = "Jagex (RuneScape)", StartUrl = "https://support.runescape.com/",
                Hint = "Sign in, then open your tickets.", Centres = new[] { new SupportCentre("ALL", "HQ", "Cambridge, UK", SupportCentre.UK) },
                Hosts = new[] { "runescape.com", "jagex.com" } },
            new SiteProfile { Key = "other", Name = "Any other site...", StartUrl = "",
                Hint = "Type or paste the address of the page that lists your tickets." },
        };

        public static SiteProfile Get(string key)
        {
            return All.FirstOrDefault(s => s.Key == key) ?? All.Last();
        }

        public static SiteProfile ForUrl(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out u)) return Get("other");
            return All.FirstOrDefault(s => s.Matches(u)) ?? Get("other");
        }
    }
}
