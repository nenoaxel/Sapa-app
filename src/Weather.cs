// Weather from Open-Meteo (free, no key). Location: the city setting, else Windows Location
// (rounded to ~1 km, named via BigDataCloud), else the internet connection's location (ipwho.is).
// Fetch() runs on a background thread.
using System;
using System.Collections.Generic;
using System.Device.Location;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class HourWeather
{
    public DateTime Time;
    public double Temp;
    public int Code;
    public bool IsDay;
}

class WeatherResult
{
    public string City = "";
    public double Temp, Hi, Lo;
    public int Code;
    public bool IsDay;
    public List<HourWeather> Hours = new List<HourWeather>();
    public string Source = "Open-Meteo", SourceUrl = "https://open-meteo.com/";
    public int Aqi = -1;          // US AQI, -1 = unknown
    public double Pm25 = -1;
}

static class IslandWeather
{
    static double D(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }
    static string S(Dictionary<string, object> m, string k)
    {
        object v;
        return m != null && m.TryGetValue(k, out v) && v != null ? v.ToString() : "";
    }

    public static WeatherResult Fetch(string city, string unit, bool useLocation)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var js = new JavaScriptSerializer();
        double lat = double.NaN, lon = 0;
        string name = "";
        using (var wc = NewClient())
        {
            if (!string.IsNullOrWhiteSpace(city))
            {
                var g = js.DeserializeObject(wc.DownloadString(
                    "https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city.Trim()))) as Dictionary<string, object>;
                var res = g != null && g.ContainsKey("results") ? g["results"] as object[] : null;
                if (res != null && res.Length > 0)
                {
                    var r0 = (Dictionary<string, object>)res[0];
                    lat = D(r0["latitude"]); lon = D(r0["longitude"]); name = S(r0, "name");
                }
            }

            if (double.IsNaN(lat) && useLocation)
            {
                try
                {
                    using (var w = new GeoCoordinateWatcher(GeoPositionAccuracy.Default))
                    {
                        if (w.TryStart(false, TimeSpan.FromSeconds(10)))
                        {
                            var sw = Stopwatch.StartNew();
                            while (w.Position.Location.IsUnknown && sw.Elapsed.TotalSeconds < 20) Thread.Sleep(300);
                            var loc = w.Position.Location;
                            if (!loc.IsUnknown)
                            {
                                lat = Math.Round(loc.Latitude, 2); lon = Math.Round(loc.Longitude, 2);
                                try
                                {
                                    var rg = js.DeserializeObject(wc.DownloadString(string.Format(CultureInfo.InvariantCulture,
                                        "https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={0}&longitude={1}&localityLanguage=en", lat, lon))) as Dictionary<string, object>;
                                    name = S(rg, "city");
                                    if (name == "") name = S(rg, "locality");
                                    if (name == "") name = S(rg, "principalSubdivision");
                                }
                                catch { }
                            }
                        }
                        w.Stop();
                    }
                }
                catch { lat = double.NaN; }
            }

            if (double.IsNaN(lat) && useLocation)
            {
                var ip = js.DeserializeObject(wc.DownloadString("https://ipwho.is/")) as Dictionary<string, object>;
                lat = D(ip["latitude"]); lon = D(ip["longitude"]); name = S(ip, "city");
            }

            if (double.IsNaN(lat)) throw new Exception("no location");   // city not found and location is off
            // Open-Meteo first; if its server doesn't answer, MET Norway (also free, no key)
            WeatherResult r;
            try { r = OpenMeteo(lat, lon, name, unit); }
            catch { r = MetNo(lat, lon, name, unit); }
            AddAirQuality(r, lat, lon);
            return r;
        }
    }

    // US AQI + PM2.5 from Open-Meteo's air-quality service (free); left at -1 if it doesn't answer
    static void AddAirQuality(WeatherResult r, double lat, double lon)
    {
        try
        {
            using (var wc = NewClient())
            {
                wc.TimeoutMs = 8000;
                var j = new JavaScriptSerializer().DeserializeObject(wc.DownloadString(string.Format(CultureInfo.InvariantCulture,
                    "https://air-quality-api.open-meteo.com/v1/air-quality?latitude={0}&longitude={1}&current=us_aqi,pm2_5", lat, lon))) as Dictionary<string, object>;
                var cur = (Dictionary<string, object>)j["current"];
                if (cur["us_aqi"] != null) r.Aqi = (int)Math.Round(D(cur["us_aqi"]));
                if (cur["pm2_5"] != null) r.Pm25 = D(cur["pm2_5"]);
            }
        }
        catch { }
    }

    // US AQI bands: name and colour (RGB)
    public static string AqiLevel(int aqi, out uint rgb)
    {
        if (aqi <= 50) { rgb = 0x30D158; return "Good"; }
        if (aqi <= 100) { rgb = 0xFFD60A; return "Moderate"; }
        if (aqi <= 150) { rgb = 0xFF9F0A; return "Unhealthy for sensitive groups"; }
        if (aqi <= 200) { rgb = 0xFF453A; return "Unhealthy"; }
        if (aqi <= 300) { rgb = 0xBF5AF2; return "Very unhealthy"; }
        rgb = 0xA2253A; return "Hazardous";
    }

    // WebClient with a sensible timeout (the default waits 100 s on a dead server)
    class QuickClient : WebClient
    {
        public int TimeoutMs = 12000;
        protected override WebRequest GetWebRequest(Uri address)
        {
            var r = base.GetWebRequest(address);
            r.Timeout = TimeoutMs;
            var h = r as HttpWebRequest;
            if (h != null) h.ReadWriteTimeout = TimeoutMs;
            return r;
        }
    }

    static QuickClient NewClient()
    {
        var wc = new QuickClient { Encoding = Encoding.UTF8 };
        wc.Headers["User-Agent"] = AppInfo.UserAgent;
        return wc;
    }

    static WeatherResult OpenMeteo(double lat, double lon, string name, string unit)
    {
        var js = new JavaScriptSerializer();
        using (var wc = NewClient())
        {
            string u = unit == "F" ? "&temperature_unit=fahrenheit" : "";
            var f = js.DeserializeObject(wc.DownloadString(string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}" +
                "&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min" +
                "&hourly=temperature_2m,weather_code,is_day&forecast_hours=6&timezone=auto&forecast_days=1{2}", lat, lon, u)))
                as Dictionary<string, object>;
            var cur = (Dictionary<string, object>)f["current"];
            var daily = (Dictionary<string, object>)f["daily"];
            var hourly = (Dictionary<string, object>)f["hourly"];
            var r = new WeatherResult
            {
                City = name,
                Temp = D(cur["temperature_2m"]),
                Code = Convert.ToInt32(cur["weather_code"]),
                IsDay = Convert.ToInt32(cur["is_day"]) == 1,
                Hi = D(((object[])daily["temperature_2m_max"])[0]),
                Lo = D(((object[])daily["temperature_2m_min"])[0])
            };
            var times = (object[])hourly["time"];
            var temps = (object[])hourly["temperature_2m"];
            var codes = (object[])hourly["weather_code"];
            var days = (object[])hourly["is_day"];
            for (int i = 1; i < Math.Min(6, times.Length); i++)
            {
                r.Hours.Add(new HourWeather
                {
                    Time = DateTime.Parse((string)times[i], CultureInfo.InvariantCulture),
                    Temp = D(temps[i]),
                    Code = Convert.ToInt32(codes[i]),
                    IsDay = Convert.ToInt32(days[i]) == 1
                });
            }
            return r;
        }
    }

    // MET Norway (api.met.no): hourly forecast in UTC with symbol names like "partlycloudy_night"
    static WeatherResult MetNo(double lat, double lon, string name, string unit)
    {
        var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        Dictionary<string, object> f;
        using (var wc = NewClient())
            f = js.DeserializeObject(wc.DownloadString(string.Format(CultureInfo.InvariantCulture,
                "https://api.met.no/weatherapi/locationforecast/2.0/compact?lat={0:0.##}&lon={1:0.##}", lat, lon))) as Dictionary<string, object>;
        var series = (object[])((Dictionary<string, object>)f["properties"])["timeseries"];
        Func<double, double> conv = c => unit == "F" ? c * 9 / 5 + 32 : c;
        var r = new WeatherResult { City = name, Hi = double.MinValue, Lo = double.MaxValue, Source = "MET Norway", SourceUrl = "https://api.met.no/" };
        bool first = true;
        DateTime now = DateTime.Now;
        foreach (var o in series.OfType<Dictionary<string, object>>())
        {
            DateTime t = DateTime.Parse((string)o["time"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal).ToLocalTime();
            var data = (Dictionary<string, object>)o["data"];
            double temp = conv(D(((Dictionary<string, object>)((Dictionary<string, object>)data["instant"])["details"])["air_temperature"]));
            string sym = "";
            if (data.ContainsKey("next_1_hours"))
                sym = S((Dictionary<string, object>)((Dictionary<string, object>)data["next_1_hours"])["summary"], "symbol_code");
            if (t.Date == now.Date) { r.Hi = Math.Max(r.Hi, temp); r.Lo = Math.Min(r.Lo, temp); }
            if (t < now.AddMinutes(-59)) continue;   // already past
            bool day = sym.EndsWith("_day") || (!sym.EndsWith("_night") && t.Hour >= 6 && t.Hour < 18);
            if (first)
            {
                first = false;
                r.Temp = temp; r.Code = MetCode(sym); r.IsDay = day;
            }
            else if (r.Hours.Count < 5)
                r.Hours.Add(new HourWeather { Time = t, Temp = temp, Code = MetCode(sym), IsDay = day });
        }
        if (r.Hi == double.MinValue) { r.Hi = r.Temp; r.Lo = r.Temp; }
        r.Hi = Math.Max(r.Hi, r.Temp); r.Lo = Math.Min(r.Lo, r.Temp);
        return r;
    }

    // MET symbol name -> the Open-Meteo (WMO) code the island already knows how to draw
    static int MetCode(string sym)
    {
        string s = sym.Split('_')[0];
        if (s.Contains("thunder")) return 95;
        if (s.Contains("snow") || s.Contains("sleet")) return 71;
        if (s.StartsWith("heavyrain")) return 65;
        if (s.Contains("rain")) return 61;
        if (s == "fog") return 45;
        if (s == "cloudy") return 3;
        if (s == "partlycloudy" || s == "fair") return 2;
        if (s == "clearsky") return 0;
        return 3;
    }

    // glyph (Segoe UI Symbol) and description for an Open-Meteo weather code
    public static void Look(int code, bool isDay, out string glyph, out string desc)
    {
        if (code == 0) { glyph = isDay ? "☀" : "☾"; desc = "Clear"; }
        else if (code == 1 || code == 2) { glyph = "⛅"; desc = "Partly cloudy"; }
        else if (code == 3) { glyph = "☁"; desc = "Cloudy"; }
        else if (code == 45 || code == 48) { glyph = "☁"; desc = "Foggy"; }
        else if (code >= 51 && code <= 57) { glyph = "☂"; desc = "Drizzle"; }
        else if ((code >= 71 && code <= 77) || code == 85 || code == 86) { glyph = "❄"; desc = "Snow"; }
        else if (code == 65 || code == 82) { glyph = "☂"; desc = "Heavy rain"; }
        else if (code >= 61 && code <= 82) { glyph = "☂"; desc = "Rain"; }
        else if (code >= 95) { glyph = "⚡"; desc = "Thunderstorm"; }
        else { glyph = "☁"; desc = "Weather"; }
    }
}
