using System;
using System.Globalization;

namespace NotchX
{
    internal static class MenuBar
    {
        public static string Clock(DateTime time, NotchSettings settings)
        {
            string fmt = settings.TwelveHourClock ? "h:mm" : "HH:mm";
            if (settings.ClockSeconds) fmt += ":ss";
            if (settings.TwelveHourClock) fmt += " tt";
            return time.ToString(fmt, CultureInfo.InvariantCulture);
        }
    }
}
