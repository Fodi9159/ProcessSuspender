// Regression tests for the hook-side taskbar decision. Built and run by
// tests/run-tests.cmd together with the app sources. Reaches the app's private
// hook state via reflection, because the hook code is not public API.
using System;
using System.Collections;
using System.Reflection;

namespace ProcessSuspenderTests
{
    internal static class TestRunner
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        static readonly Type App = typeof(ProcessSuspenderApp);
        static int failures;

        public static int Main(string[] args)
        {
            Test("EmptyFreshCache_ForeignTaskbarClick_StaysFrozen", EmptyFreshCacheForeignClickStaysFrozen);
            Test("EmptyStaleCache_FallsBackToResumeFirst", EmptyStaleCacheFallsBack);
            Test("LegacyMode_EmptyCache_StillResumes", LegacyModeEmptyCacheResumes);
            Test("PopulatedCache_ForeignButton_StaysFrozen", PopulatedForeignButtonStaysFrozen);
            Test("PopulatedCache_TargetButton_Resumes", PopulatedTargetButtonResumes);
            Test("PopulatedCache_EmptyGap_StaysFrozen", PopulatedEmptyGapStaysFrozen);
            Test("UnknownTargetIdentity_ButtonClick_Resumes", UnknownIdentityButtonResumes);
            Test("TrayClick_EmptyCache_StaysFrozen", TrayClickStaysFrozen);
            Test("AutoDetect_SteamPath_IsGame", AutoDetectSteamPath);
            Test("AutoDetect_EpicAndGogPaths_AreGames", AutoDetectOtherStorePaths);
            Test("AutoDetect_NotepadPath_NotGame", AutoDetectNotepadNotGame);
            Test("AutoDetect_ExcludedApps_Rejected", AutoDetectExcludedApps);
            Test("AutoDetect_FullscreenStyle_Rules", AutoDetectFullscreenStyleRules);
            Test("AutoDetect_CoversMonitor_Tolerance", AutoDetectCoversMonitor);
            Test("AutoDetect_WindowsSystemPath_Rejected", AutoDetectWindowsSystemPath);
            Test("Startup_UnarmedTarget_Held", UnarmedTargetHeld);
            Test("Startup_WindowTransition_Held", WindowTransitionHeld);
            Test("Startup_DeadWindow_Held", DeadWindowTargetHeld);
            Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        static void Test(string name, Action body)
        {
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }

        static void Assert(bool cond, string msg) { if (!cond) throw new Exception(msg); }

        static IList List(string field) { return (IList)App.GetField(field, Any).GetValue(null); }
        static void SetField(string field, object value) { App.GetField(field, Any).SetValue(null, value); }

        static object Button(int left, int top, int right, int bottom, string name, string appPath)
        {
            Type t = App.GetNestedType("TrayButtonInfo", Any);
            object b = Activator.CreateInstance(t, true);
            t.GetField("Left").SetValue(b, left);
            t.GetField("Top").SetValue(b, top);
            t.GetField("Right").SetValue(b, right);
            t.GetField("Bottom").SetValue(b, bottom);
            t.GetField("Name").SetValue(b, name);
            t.GetField("AppPath").SetValue(b, appPath);
            return b;
        }

        // Resets all hook-visible state to a known scenario.
        static void Arrange(string trayMode, bool stale, bool recent, bool targetButtonPresent,
            string[] targetExes, object[] buttons)
        {
            SetField("trayMode", Enum.Parse(App.GetNestedType("TrayMode", Any), trayMode));
            SetField("taskbarButtonsStale", stale);
            SetField("hookButtonsRecent", recent);
            SetField("hookTargetButtonPresent", targetButtonPresent);
            IList exes = List("hookTargetExePaths");
            exes.Clear();
            foreach (string e in targetExes) exes.Add(e);
            List("hookTargetTitles").Clear();
            IList bs = List("taskbarButtons");
            bs.Clear();
            foreach (object b in buttons) bs.Add(b);
        }

        static bool Hit(int x, int y, out string match)
        {
            MethodInfo m = App.GetMethod("CheapTaskbarHit", Any);
            object[] args = { x, y, null };
            bool result = (bool)m.Invoke(null, args);
            match = (string)args[2];
            return result;
        }

        const string TargetExe = "c:/games/cronos/cronos-win64-shipping.exe";
        const string NotepadExe = "c:/windows/system32/notepad.exe";

        // Two buttons on a 1080p taskbar: foreign Notepad at x 100..180, target game at x 200..280.
        static object[] TwoButtons()
        {
            return new object[] {
                Button(100, 1040, 180, 1080, "Notepad", NotepadExe),
                Button(200, 1040, 280, 1080, "Cronos", TargetExe),
            };
        }

        // Bug: the worker empties the button cache for the whole UIA walk. A foreign
        // click during that window found no buttons and fell through to resume-first,
        // which woke the suspended game for 1-2 s. A fresh, empty cache must not resume.
        static void EmptyFreshCacheForeignClickStaysFrozen()
        {
            Arrange("Uia", false, true, false, new[] { TargetExe }, new object[0]);
            string match;
            bool resume = Hit(150, 1060, out match);
            Assert(!resume, "resumed on empty fresh cache (match=\"" + match + "\")");
        }

        static void EmptyStaleCacheFallsBack()
        {
            Arrange("Uia", true, false, false, new[] { TargetExe }, new object[0]);
            string match;
            Assert(Hit(150, 1060, out match), "stale empty cache must keep resume-first (match=\"" + match + "\")");
        }

        static void LegacyModeEmptyCacheResumes()
        {
            Arrange("Legacy", true, false, false, new[] { TargetExe }, new object[0]);
            string match;
            Assert(Hit(150, 1060, out match), "Legacy mode must keep resume-first (match=\"" + match + "\")");
        }

        static void PopulatedForeignButtonStaysFrozen()
        {
            Arrange("Uia", false, true, false, new[] { TargetExe }, TwoButtons());
            string match;
            Assert(!Hit(150, 1060, out match), "foreign button resumed (match=\"" + match + "\")");
        }

        static void PopulatedTargetButtonResumes()
        {
            Arrange("Uia", false, true, true, new[] { TargetExe }, TwoButtons());
            string match;
            Assert(Hit(250, 1060, out match), "target button did not resume (match=\"" + match + "\")");
        }

        static void PopulatedEmptyGapStaysFrozen()
        {
            Arrange("Uia", true, false, false, new[] { TargetExe }, TwoButtons());
            string match;
            Assert(!Hit(600, 1060, out match), "gap far from buttons resumed (match=\"" + match + "\")");
        }

        static void UnknownIdentityButtonResumes()
        {
            Arrange("Uia", false, true, false, new string[0], TwoButtons());
            string match;
            Assert(Hit(150, 1060, out match), "unknown identity must resume-first (match=\"" + match + "\")");
        }

        // Start, tray and clock are rejected before any cache fallback runs.
        static void TrayClickStaysFrozen()
        {
            Arrange("Uia", false, true, false, new[] { TargetExe }, new object[0]);
            IList bars = List("hookTaskbarRects");
            IList sys = List("hookSystemRects");
            bars.Clear();
            sys.Clear();
            Type rectType = App.GetNestedType("RECT", Any);
            object bar = Activator.CreateInstance(rectType, true);
            rectType.GetField("Left").SetValue(bar, 0);
            rectType.GetField("Top").SetValue(bar, 1030);
            rectType.GetField("Right").SetValue(bar, 1920);
            rectType.GetField("Bottom").SetValue(bar, 1080);
            bars.Add(bar);
            object tray = Activator.CreateInstance(rectType, true);
            rectType.GetField("Left").SetValue(tray, 1700);
            rectType.GetField("Top").SetValue(tray, 1030);
            rectType.GetField("Right").SetValue(tray, 1900);
            rectType.GetField("Bottom").SetValue(tray, 1080);
            sys.Add(tray);
            MethodInfo m = App.GetMethod("CheapSwitchHit", Any);
            object[] args = { 1800, 1060, null };
            bool resume = (bool)m.Invoke(null, args);
            bars.Clear();
            sys.Clear();
            Assert(!resume, "tray click resumed (match=\"" + args[2] + "\")");
        }

        // ---- auto game detection helpers ----
        static object Invoke(string method, params object[] args)
        {
            return App.GetMethod(method, Any).Invoke(null, args);
        }

        static object Rect(int left, int top, int right, int bottom)
        {
            Type t = App.GetNestedType("RECT", Any);
            object r = Activator.CreateInstance(t, true);
            t.GetField("Left").SetValue(r, left);
            t.GetField("Top").SetValue(r, top);
            t.GetField("Right").SetValue(r, right);
            t.GetField("Bottom").SetValue(r, bottom);
            return r;
        }

        static bool IsGamePath(string p)
        {
            return (bool)Invoke("IsGameInstallPath", p);
        }

        static void AutoDetectSteamPath()
        {
            Assert(IsGamePath(@"C:\Program Files (x86)\Steam\steamapps\common\Cronos\Cronos.exe"),
                "steamapps\\common path not detected");
            Assert(IsGamePath("D:/SteamLibrary/steamapps/common/Game/game.exe"),
                "forward-slash steam path not detected");
        }

        static void AutoDetectOtherStorePaths()
        {
            Assert(IsGamePath(@"C:\Program Files\Epic Games\SomeGame\Binaries\Win64\Game.exe"), "Epic path not detected");
            Assert(IsGamePath(@"C:\GOG Games\SomeGame\game.exe"), "GOG path not detected");
            Assert(IsGamePath(@"C:\XboxGames\SomeGame\Content\game.exe"), "Xbox path not detected");
            Assert(IsGamePath(@"C:\Program Files\Riot Games\SomeGame\game.exe"), "Riot path not detected");
        }

        static void AutoDetectNotepadNotGame()
        {
            Assert(!IsGamePath(@"C:\Windows\System32\notepad.exe"), "notepad wrongly detected as game");
            Assert(!IsGamePath(""), "empty path wrongly detected as game");
        }

        static void AutoDetectExcludedApps()
        {
            Assert((bool)Invoke("IsAutoLockExcluded", "chrome.exe"), "chrome.exe not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "msedge"), "msedge not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "explorer"), "explorer not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "steamwebhelper"), "steamwebhelper not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "EpicGamesLauncher.exe"), "EpicGamesLauncher not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "TextInputHost.exe"), "TextInputHost not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "framepacer.exe"), "framepacer not excluded");
            Assert((bool)Invoke("IsAutoLockExcluded", "LosslessScaling.exe"), "LosslessScaling not excluded");
            Assert(!(bool)Invoke("IsAutoLockExcluded", "Cronos-Win64-Shipping.exe"), "game exe wrongly excluded");
        }

        static void AutoDetectWindowsSystemPath()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sysApp = System.IO.Path.Combine(win, @"SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\TextInputHost.exe");
            Assert((bool)Invoke("IsWindowsSystemPath", sysApp), "Windows SystemApps path not rejected");
            Assert(!(bool)Invoke("IsWindowsSystemPath", @"D:\SteamLibrary\steamapps\common\Game\game.exe"), "game path wrongly rejected");
            Assert(!(bool)Invoke("IsWindowsSystemPath", ""), "empty path wrongly rejected");
        }

        static void AutoDetectFullscreenStyleRules()
        {
            long caption = 0x00C00000;
            long popup = 0x80000000;
            Assert(!(bool)Invoke("IsFullscreenGameStyle", false, false, caption), "captioned window treated as fullscreen game");
            Assert((bool)Invoke("IsFullscreenGameStyle", false, false, popup), "captionless popup not treated as fullscreen game");
            Assert(!(bool)Invoke("IsFullscreenGameStyle", false, true, popup), "maximized popup treated as fullscreen game");
            Assert(!(bool)Invoke("IsFullscreenGameStyle", true, false, popup), "minimized popup treated as fullscreen game");
        }

        static void AutoDetectCoversMonitor()
        {
            object mon = Rect(0, 0, 1920, 1080);
            Assert((bool)Invoke("CoversMonitor", Rect(0, 0, 1920, 1080), mon), "exact fullscreen not covered");
            Assert((bool)Invoke("CoversMonitor", Rect(-1, -1, 1921, 1081), mon), "oversized fullscreen not covered");
            Assert(!(bool)Invoke("CoversMonitor", Rect(0, 0, 1920, 1030), mon), "window above taskbar wrongly covered");
            Assert(!(bool)Invoke("CoversMonitor", Rect(100, 100, 800, 600), mon), "small window wrongly covered");
        }

        // ---- startup / display-switch protection ----
        // Bug: auto-lock suspended a game mid-launch because its window lost
        // focus while switching from windowed to borderless/fullscreen. A target
        // must not be suspended before it has been foreground once, while its
        // window is gone (waiting for the replacement), or right after the
        // window changed shape. No launch-age timer is involved.
        static object NewTarget()
        {
            return Activator.CreateInstance(App.GetNestedType("WindowTarget", Any), true);
        }

        static void SetTargetField(object target, string field, object value)
        {
            target.GetType().GetField(field, Any).SetValue(target, value);
        }

        static void UnarmedTargetHeld()
        {
            object t = NewTarget();
            DateTime now = DateTime.UtcNow;
            Assert((bool)Invoke("IsWindowTargetHeld", t, false, now), "unarmed target not held");
            SetTargetField(t, "Armed", true);
            Assert(!(bool)Invoke("IsWindowTargetHeld", t, false, now), "armed settled target wrongly held");
            Assert((bool)Invoke("IsWindowTargetHeld", t, true, now), "switch gesture hold ignored");
        }

        static void WindowTransitionHeld()
        {
            object t = NewTarget();
            DateTime now = DateTime.UtcNow;
            SetTargetField(t, "Armed", true);
            SetTargetField(t, "LastWindowChangeAt", now);
            Assert((bool)Invoke("IsWindowTargetHeld", t, false, now), "target mid window change not held");
            Assert((bool)Invoke("IsWindowTargetHeld", t, false, now.AddMilliseconds(1000)), "target held less than grace");
            SetTargetField(t, "LastWindowChangeAt", now.AddMilliseconds(-4000));
            Assert(!(bool)Invoke("IsWindowTargetHeld", t, false, now), "target held long after window change");
        }

        static void DeadWindowTargetHeld()
        {
            object t = NewTarget();
            DateTime now = DateTime.UtcNow;
            SetTargetField(t, "Armed", true);
            SetTargetField(t, "HwndDeadSince", now);
            Assert((bool)Invoke("IsWindowTargetHeld", t, false, now), "target waiting for replacement window not held");
        }
    }
}
