// Switches used only when testing (preview walk-throughs, test folders, CPU/GPU drawing).
// They exist only in a test build (.\build.ps1 -Test); the normal build ignores them all.
static class TestHooks
{
    public static string Env(string name)
    {
#if SAPA_TEST
        return System.Environment.GetEnvironmentVariable(name);
#else
        return null;
#endif
    }
}
