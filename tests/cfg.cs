// Writes the page-reader config the app uses (UTF-8) for the JS tests:  mono cfg.exe tests/js/cfg.json
class C
{
    static void Main(string[] a)
    {
        System.IO.File.WriteAllText(a[0], TicketWatch.TicketParser.ScriptConfig(null, null), new System.Text.UTF8Encoding(false));
    }
}
