namespace TicketWatch
{
#if !PRIVATE_BUILD
    /// <summary>Public build: no Discord details built in - each user sets their own (Settings > Discord > Set up Discord...).
    /// A private build for one person can define PRIVATE_BUILD and supply its own BuildDefaults in a file kept out of the repo.</summary>
    static class BuildDefaults
    {
        public const string DiscordWebhook = "";
        public const string DiscordUserId = "";
    }
#endif
}
