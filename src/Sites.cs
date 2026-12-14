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
        public string HqCity;          // company HQ, for the clock
        public string HqZone;          // Windows time zone id

        public bool Matches(Uri u)
        {
            if (u == null) return false;
            string h = u.Host.ToLowerInvariant();
            return Hosts.Any(x => h == x || h.EndsWith("." + x, StringComparison.Ordinal));
        }
    }

    public static class Sites
    {
        public static readonly List<SiteProfile> All = new List<SiteProfile>
        {
            new SiteProfile { Key = "blizzard", Name = "Blizzard / Battle.net", StartUrl = "https://support.blizzard.com/",
                Hint = "Log in, then click My tickets (top right).", IdPattern = "[A-Z]{2}\\d{6,}", HqCity = "Irvine, CA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "blizzard.com", "battle.net" } },
            new SiteProfile { Key = "riot", Name = "Riot Games (League, VALORANT, TFT)", StartUrl = "https://support.riotgames.com/",
                Hint = "Sign in, then open My Tickets. Tickets are listed per game's support site.", HqCity = "Los Angeles, CA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "riotgames.com" } },
            new SiteProfile { Key = "steam", Name = "Steam", StartUrl = "https://help.steampowered.com/",
                Hint = "Sign in, then open View my help requests.", HqCity = "Bellevue, WA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "steampowered.com", "steamcommunity.com" } },
            new SiteProfile { Key = "epic", Name = "Epic Games (Fortnite, Epic Store)", StartUrl = "https://www.epicgames.com/help/en-US/",
                Hint = "Sign in, then click My requests (envelope icon, top right).", HqCity = "Cary, NC", HqZone = "Eastern Standard Time",
                Hosts = new[] { "epicgames.com" } },
            new SiteProfile { Key = "ea", Name = "EA", StartUrl = "https://help.ea.com/en/my-cases/",
                Hint = "Sign in to see My cases.", HqCity = "Redwood City, CA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "ea.com" } },
            new SiteProfile { Key = "rockstar", Name = "Rockstar Games", StartUrl = "https://support.rockstargames.com/",
                Hint = "Sign in, open the menu (top left) > My Dashboard > Tickets.", HqCity = "New York, NY", HqZone = "Eastern Standard Time",
                Hosts = new[] { "rockstargames.com" } },
            new SiteProfile { Key = "ubisoft", Name = "Ubisoft", StartUrl = "https://www.ubisoft.com/en-gb/help",
                Hint = "Sign in, then open your cases / support history.", HqCity = "Saint-Mande, France", HqZone = "Romance Standard Time",
                Hosts = new[] { "ubisoft.com" } },
            new SiteProfile { Key = "activision", Name = "Activision (Call of Duty)", StartUrl = "https://support.activision.com/",
                Hint = "Sign in, then open your cases or appeal status.", HqCity = "Santa Monica, CA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "activision.com" } },
            new SiteProfile { Key = "xbox", Name = "Xbox / Microsoft", StartUrl = "https://support.xbox.com/",
                Hint = "Sign in, then open your support requests.", HqCity = "Redmond, WA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "xbox.com", "microsoft.com" } },
            new SiteProfile { Key = "bethesda", Name = "Bethesda", StartUrl = "https://help.bethesda.net/",
                Hint = "Sign in, then open My Tickets.", HqCity = "Rockville, MD", HqZone = "Eastern Standard Time",
                Hosts = new[] { "bethesda.net" } },
            new SiteProfile { Key = "bungie", Name = "Bungie (Destiny)", StartUrl = "https://help.bungie.net/",
                Hint = "Sign in, then open your requests.", HqCity = "Bellevue, WA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "bungie.net" } },
            new SiteProfile { Key = "discord", Name = "Discord", StartUrl = "https://support.discord.com/hc/en-us/requests",
                Hint = "Sign in to see My activities / requests.", HqCity = "San Francisco, CA", HqZone = "Pacific Standard Time",
                Hosts = new[] { "discord.com" } },
            new SiteProfile { Key = "jagex", Name = "Jagex (RuneScape)", StartUrl = "https://support.runescape.com/",
                Hint = "Sign in, then open your tickets.", HqCity = "Cambridge, UK", HqZone = "GMT Standard Time",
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
