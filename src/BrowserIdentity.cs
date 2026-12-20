namespace SecondMe
{
    static class BrowserIdentity
    {
        public static string Key(string processName)
        {
            string key=(processName??"").ToLowerInvariant();
            switch(key)
            {
                case "chrome": case "chromium": case "msedge": case "brave":
                case "vivaldi": case "opera": case "firefox": case "waterfox":
                case "librewolf": case "floorp": case "zen": case "qqbrowser":
                case "360se": case "360chrome": case "360chromex": case "sogouexplorer":
                    return key;
                default: return null;
            }
        }
    }
}
