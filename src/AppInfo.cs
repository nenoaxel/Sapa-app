// The app's name, version and identifiers in one place, so a rename is a one-line change.
using System;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle(AppInfo.Name)]
[assembly: AssemblyDescription(AppInfo.Name + " - a little helper at the top of your screen")]
[assembly: AssemblyProduct(AppInfo.Name)]
[assembly: AssemblyCompany(AppInfo.Name)]
[assembly: AssemblyVersion(AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(AppInfo.Version + ".0")]

static class AppInfo
{
    public const string Name = "Sapa";
    public const string Version = "0.9.0";                     // pre-release until the public launch
    public const string Author = "nenoaxel";                   // shown in About
    public const string DonateUrl = "";                        // e.g. a Ko-fi or GitHub Sponsors page; About shows a link once set
    public const string Id = "Sapa";                           // data folder, task, Apps entry, mutexes
    public const string UserAgent = Name + "/" + Version + " (Windows desktop app)";

    // the app's earlier name on this machine: settings are carried over once
    public const string OldId = "DynamicIsland";
    public const string OldTask = "Dynamic Island";
}
