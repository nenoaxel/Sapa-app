using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// %LOCALAPPDATA%\Sapa\settings.json
class IslandSettings
{
    // DI_DATADIR (testing only) points a test copy at its own settings folder
    public static readonly string DataDir =
        !string.IsNullOrEmpty(TestHooks.Env("DI_DATADIR")) ? TestHooks.Env("DI_DATADIR") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Id);

    readonly string path;
    readonly Dictionary<string, object> d = new Dictionary<string, object>();

    public IslandSettings()
    {
        d["syncAccent"] = false;   // changes Windows' own colours: off until someone turns it on
        d["widgets"] = false;
        d["nowPlaying"] = false;
        d["nowPlayingScreen"] = "";
        d["widgetScreen"] = "";
        d["widgetPosScreen"] = "";
        d["city"] = "";            // empty = Windows Location
        d["tempUnit"] = "C";
        d["focusMin"] = 25;
        d["shortMin"] = 5;
        d["longMin"] = 15;
        d["glass"] = true;
        d["hideFullscreen"] = true;
        d["lyrics"] = true;
        d["lyricsOnline"] = true;  // look songs up on LRCLIB (title, artist, length are sent)
        d["useLocation"] = true;   // weather follows Windows Location / the internet connection's area
        d["privacyDot"] = true;    // camera / microphone indicator
        d["welcomed"] = false;     // the first-run welcome has been seen
        d["tipsLeft"] = 3;         // how many more times the notch shows its "how to use me" tip
        d["downloads"] = true;
        d["screenshots"] = true;
        d["airWarn"] = true;
        // second clock (+ exchange rate) on the Today page; off for new users
        d["homeOn"] = false;
        d["homeLabel"] = "";
        d["homeTz"] = "";          // Windows time zone id
        d["homeCurrency"] = "";    // e.g. "IDR"; empty = no exchange rate
        d["localCurrency"] = "";   // empty = from Windows' region setting
        d["homeZone"] = "";        // older setting (Indonesian zones), migrated below
        d["airWarnedDay"] = "";
        d["widgetX"] = null;
        d["widgetY"] = null;

        Directory.CreateDirectory(DataDir);
        path = Path.Combine(DataDir, "settings.json");
        try
        {
            var saved = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (saved != null)
            {
                foreach (var kv in saved)
                    if (d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;
                // someone upgrading has already been using it: no welcome screen for them
                if (!saved.ContainsKey("welcomed")) d["welcomed"] = true;
                if (!saved.ContainsKey("tipsLeft")) d["tipsLeft"] = 0;
                // earlier versions had a fixed Indonesia clock with an NT$ -> Rupiah rate
                if (!saved.ContainsKey("homeOn") && saved.ContainsKey("homeZone") && Str("homeZone") != "")
                {
                    string z = Str("homeZone");
                    d["homeOn"] = true;
                    d["homeLabel"] = "Indonesia · " + z;
                    d["homeTz"] = z == "WITA" ? "Singapore Standard Time" : z == "WIT" ? "Tokyo Standard Time" : "SE Asia Standard Time";
                    d["homeCurrency"] = "IDR";
                    d["localCurrency"] = "TWD";
                    d["homeZone"] = "";
                }
            }
        }
        catch { }
        Save();
    }

    public bool Bool(string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v is bool && (bool)v;
    }

    public int Int(string k, int def)
    {
        object v;
        if (d.TryGetValue(k, out v) && v != null) { try { return Convert.ToInt32(v); } catch { } }
        return def;
    }

    public string Str(string k)
    {
        object v;
        return d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
    }

    public void Set(string k, object v) { d[k] = v; }

    public void Save()
    {
        try { File.WriteAllText(path, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false)); } catch { }
    }
}
