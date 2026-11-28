// Second clock on the Today page: any time zone, with an optional exchange rate from the local
// currency (Windows' region, or a chosen one) to another. Rates come from open.er-api.com (free,
// no key, updated daily) and are cached so they still show offline. Off until set in Settings.
// Also: the once-a-day bad-air warning.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

partial class Island
{
    TextBlock PdHomeLabel, PdHomeTime, PdRate;
    StackPanel PdHome;
    double rate = -1;            // 1 local = rate home
    string rateKey = "";         // "TWD>IDR" the cached rate is for
    DateTime rateNext = DateTime.MinValue;
    bool rateBusy;
    static readonly string RateFile = Path.Combine(IslandSettings.DataDir, "rate.txt");

    void BuildHome()
    {
        PdHome = F<StackPanel>("PdHome");
        PdHomeLabel = F<TextBlock>("PdHomeLabel"); PdHomeTime = F<TextBlock>("PdHomeTime"); PdRate = F<TextBlock>("PdRate");
        PdHomeLabel.Foreground = subBrush; PdRate.Foreground = subBrush;
        try
        {
            // "rate|saved-at|TWD>IDR" (older files have no third part: they were TWD>IDR)
            var parts = File.ReadAllText(RateFile).Split('|');
            rate = double.Parse(parts[0], CultureInfo.InvariantCulture);
            rateKey = parts.Length > 2 ? parts[2] : "TWD>IDR";
        }
        catch { }
        UpdateHome();
    }

    TimeZoneInfo HomeTz
    {
        get { try { return TimeZoneInfo.FindSystemTimeZoneById(settings.Str("homeTz")); } catch { return null; } }
    }

    string LocalCurrency
    {
        get
        {
            string c = settings.Str("localCurrency").Trim().ToUpperInvariant();
            if (c != "") return c;
            try { return RegionInfo.CurrentRegion.ISOCurrencySymbol; } catch { return ""; }
        }
    }

    string HomeCurrency
    {
        get
        {
            string c = settings.Str("homeCurrency").Trim().ToUpperInvariant();
            return c.Length == 3 && c != LocalCurrency ? c : "";
        }
    }

    void UpdateHome()
    {
        var tz = HomeTz;
        bool on = settings.Bool("homeOn") && tz != null;
        PdHome.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;

        var home = TimeZoneInfo.ConvertTime(DateTime.Now, tz);
        double diff = Math.Round((home - DateTime.Now).TotalHours * 4) / 4;
        string rel = diff == 0 ? "same time" : (diff > 0 ? "+" : "−") + Math.Abs(diff).ToString("0.##") + " h";
        string label = settings.Str("homeLabel").Trim();
        if (label == "") label = tz.Id.Replace(" Standard Time", "");
        PdHomeLabel.Text = label.ToUpperInvariant() + " · " + rel;
        PdHomeTime.Text = home.ToString("t") + (home.Date != DateTime.Today ? (home.Date > DateTime.Today ? "  (tmrw)" : "  (yest.)") : "");

        string from = LocalCurrency, to = HomeCurrency, key = from + ">" + to;
        if (to == "" || from == "") { PdRate.Text = ""; return; }
        PdRate.Text = rate > 0 && rateKey == key ? Money(from, 100) + " = " + Money(to, rate * 100) : "";
        if (Welcomed && !rateBusy && (DateTime.Now >= rateNext || rateKey != key)) FetchRate(from, to);
    }

    // "NT$100", "Rp 55.427", "€9", "$3.15": the currency's own symbol and number style
    static readonly Dictionary<string, Tuple<string, CultureInfo>> currencyLook = new Dictionary<string, Tuple<string, CultureInfo>>();

    static string Money(string code, double amount)
    {
        Tuple<string, CultureInfo> look;
        if (!currencyLook.TryGetValue(code, out look))
        {
            look = Tuple.Create(code + " ", CultureInfo.InvariantCulture);
            foreach (var c in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
            {
                try
                {
                    var r = new RegionInfo(c.Name);
                    if (r.ISOCurrencySymbol != code) continue;
                    string sym = r.CurrencySymbol;
                    look = Tuple.Create(char.IsLetter(sym[sym.Length - 1]) ? sym + " " : sym, c);
                    break;
                }
                catch { }
            }
            currencyLook[code] = look;
        }
        return look.Item1 + amount.ToString(amount >= 100 ? "N0" : "N2", look.Item2);
    }

    void FetchRate(string from, string to)
    {
        rateBusy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            double r = -1;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient { Encoding = Encoding.UTF8 })
                {
                    wc.Headers["User-Agent"] = AppInfo.UserAgent;
                    var j = new JavaScriptSerializer().DeserializeObject(wc.DownloadString("https://open.er-api.com/v6/latest/" + from)) as Dictionary<string, object>;
                    var rates = j != null && j.ContainsKey("rates") ? j["rates"] as Dictionary<string, object> : null;
                    if (rates != null && rates.ContainsKey(to)) r = Convert.ToDouble(rates[to], CultureInfo.InvariantCulture);
                }
            }
            catch { }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                rateBusy = false;
                if (r > 0)
                {
                    rate = r;
                    rateKey = from + ">" + to;
                    rateNext = DateTime.Now.AddHours(6);
                    try { File.WriteAllText(RateFile, r.ToString(CultureInfo.InvariantCulture) + "|" + DateTime.Now.ToString("s") + "|" + rateKey); } catch { }
                    Safe(UpdateHome);
                }
                else rateNext = DateTime.Now.AddMinutes(10);
            }));
        });
    }

    // pop up once a day when the air turns unhealthy (and again if it gets worse that day)
    void WarnAir(int aqi, string level)
    {
        if (!settings.Bool("airWarn") || aqi <= 100) return;
        int band = aqi <= 150 ? 1 : aqi <= 200 ? 2 : aqi <= 300 ? 3 : 4;
        string today = DateTime.Today.ToString("yyyy-MM-dd");
        string[] prev = settings.Str("airWarnedDay").Split('|');
        if (prev.Length == 2 && prev[0] == today && int.Parse(prev[1]) >= band) return;
        settings.Set("airWarnedDay", today + "|" + band);
        settings.Save();
        uint rgb;
        IslandWeather.AqiLevel(aqi, out rgb);
        var col = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        ShowHud("", col, "Air: " + level, null, "AQI " + aqi, null, 5000);
    }
}
