using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;

namespace TicketWatch
{
    /// <summary>The built-in alert sounds (all synthesised for this project - see assets/make_sounds.py).</summary>
    public static class Sounds
    {
        public static readonly KeyValuePair<string, string>[] BuiltIn =
        {
            new KeyValuePair<string, string>("foghorn", "Ship's fog horn"),
            new KeyValuePair<string, string>("shipbell", "Ship's bell"),
            new KeyValuePair<string, string>("klaxon", "Klaxon (a-oo-ga)"),
            new KeyValuePair<string, string>("siren", "Two-tone siren"),
            new KeyValuePair<string, string>("alarmclock", "Alarm clock"),
            new KeyValuePair<string, string>("gong", "Gong"),
            new KeyValuePair<string, string>("retro", "Retro game jingle"),
            new KeyValuePair<string, string>("chime", "Gentle chime"),
        };
        public const string None = "none";
        public const string Custom = "custom";

        public static string Label(string key)
        {
            if (key == None) return L.T("(no sound)");
            if (key == Custom) return L.T("Custom .wav file");
            var k = BuiltIn.FirstOrDefault(x => x.Key == key);
            return k.Value != null ? L.T(k.Value) : key;
        }

        public static bool IsKnown(string key)
        {
            return key == None || key == Custom || BuiltIn.Any(x => x.Key == key);
        }

        /// <summary>
        /// Scales the samples of a 16-bit PCM WAV by volume (0..1) and returns a new WAV.
        /// Non-16-bit or unreadable files are returned unchanged.
        /// </summary>
        public static byte[] ScaleWav(byte[] wav, double volume)
        {
            if (wav == null || wav.Length < 44) return wav;
            volume = Math.Max(0, Math.Min(1, volume));
            if (volume >= 0.999) return wav;
            if (wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F' || wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E') return wav;
            int pos = 12, bits = 0;
            var outWav = (byte[])wav.Clone();
            while (pos + 8 <= wav.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
                int size = BitConverter.ToInt32(wav, pos + 4);
                int body = pos + 8;
                if (size < 0 || body + size > wav.Length) size = wav.Length - body;
                if (id == "fmt " && size >= 16)
                {
                    int format = BitConverter.ToInt16(wav, body);
                    bits = BitConverter.ToInt16(wav, body + 14);
                    if (format != 1 || bits != 16) return wav;   // only plain PCM 16-bit is scaled
                }
                else if (id == "data" && bits == 16)
                {
                    for (int i = body; i + 1 < body + size; i += 2)
                    {
                        int s = (short)(wav[i] | (wav[i + 1] << 8));
                        s = (int)Math.Round(s * volume);
                        outWav[i] = (byte)(s & 0xFF);
                        outWav[i + 1] = (byte)((s >> 8) & 0xFF);
                    }
                    return outWav;
                }
                pos = body + size + (size & 1);
            }
            return wav;
        }
    }

    /// <summary>Plays alert sounds at the chosen volume. Lives in App; one sound at a time.</summary>
    sealed class SoundBox
    {
        SoundPlayer player;
        MemoryStream stream;

        public void Play(string key, int volumePercent, string customPath)
        {
            if (key == Sounds.None || volumePercent <= 0) return;
            byte[] data = Load(key, customPath);
            if (data == null) { SystemSounds.Exclamation.Play(); return; }
            data = Sounds.ScaleWav(data, volumePercent / 100.0);
            try { if (player != null) player.Stop(); } catch { }
            stream = new MemoryStream(data);
            player = new SoundPlayer(stream);
            player.Load();
            player.Play();
        }

        static byte[] Load(string key, string customPath)
        {
            try
            {
                if (key == Sounds.Custom)
                    return !string.IsNullOrEmpty(customPath) && File.Exists(customPath) ? File.ReadAllBytes(customPath) : null;
                // 1.x/2.x compatibility: a foghorn.wav next to the exe replaces the built-in horn
                if (key == "foghorn")
                {
                    string old = Path.Combine(Paths.ExeDir, "foghorn.wav");
                    if (File.Exists(old)) return File.ReadAllBytes(old);
                }
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TicketWatch.sounds." + key + ".wav"))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch (Exception ex)
            {
                Log.Write("Couldn't load sound '" + key + "': " + ex.Message);
                return null;
            }
        }
    }
}
