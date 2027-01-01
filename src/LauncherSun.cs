using System;
using System.Windows;

namespace Winnow;

/// Dark when the sun is down, where you are.
sealed partial class Launcher
{
    /// Changed by hand while it goes by the sun, it only stays like that until the next day.
    Item DarkChoice()
    {
        var i = Choice("Dark mode", Glyphs.Moon, ["Off", "On", "At sunset"], cfg.DarkAtSunset ? 2 : Config.WindowsIsDark ? 1 : 0, n =>
        {
            if (n == 2) { SunOn(true); return; }
            SunOn(false);
            Config.WindowsIsDark = n == 1;
            ApplyTheme();
        });
        i.By = SunSays();
        return i;
    }

    void SunOn(bool on)
    {
        (cfg.DarkAtSunset, cfg.SunLast, cfg.SunHold) = (on, null, default);
        cfg.Save();
        if (!on) return;
        if (cfg.City == null) Motion.Soon(() => { if (!open) return; Go(CityPage); Say("Choose your city first, for its sunset"); }, 60);
        else FollowSun();
    }

    string SunSays()
    {
        if (!cfg.DarkAtSunset) return "";
        if (cfg.City is not { } c) return "Needs your weather city";
        var now = DateTime.Now;
        if (now < cfg.SunHold) return "Changed by hand, so it waits until sunrise";
        return Sun.Here(now.Date, c, out _) is not var (rise, set) ? "" : now >= rise && now < set ? $"Dark today at {set.ToShortTimeString()}" : $"Light again at {Sun.NextRise(now, c).ToShortTimeString()}";
    }

    void FollowSun()
    {
        if (!cfg.DarkAtSunset || cfg.City is not { } c || WinKey.GameIsFullScreen()) return; // everything is drawn again for it
        var (to, last, hold) = Sun.Step(DateTime.Now, Config.WindowsIsDark, cfg.SunLast, cfg.SunHold, c);
        if (to is { } dark) { Config.WindowsIsDark = dark; ApplyTheme(); }
        if (last == cfg.SunLast && hold == cfg.SunHold) return;
        (cfg.SunLast, cfg.SunHold) = (last, hold);
        cfg.Save();
        Refresh(open && view == Screen);
    }
}
