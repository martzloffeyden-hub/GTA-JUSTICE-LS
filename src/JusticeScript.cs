using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;

namespace JusticeLS
{
    // JUSTICE LS: crimes are no longer forgotten. Cases follow California criminal procedure,
    // prisoner transport between Bolingbroke and the courthouse, protests on the steps during big trials.
    // Built for Intel Iris Xe: everything visible exists only near you, crowds are capped, logic runs twice a second.
    public sealed partial class JusticeScript : Script
    {
        private const string IniPath = @"scripts\JusticeLS.ini";
        private const string LogPath = @"scripts\JusticeLS.log";
        private const string SavePath = @"scripts\JusticeLS.state";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly Random rng = new Random();

        // ---- config
        private bool enabled = true, notify = true, news = true, warrantsOn = true, courtDatesOn = true, sentencesOn = true, protestsOn = true, busesOn = true;
        private float pace = 1f, arrestsPerDay = 3f, highPerMonth = 3f;
        private int maxCrowd = 14, maxPolice = 6;
        private Vector3 court = new Vector3(-544.9f, -204.4f, 38.2f), prison = new Vector3(1847.5f, 2586.0f, 45.7f);
        private float courtHeading = float.NaN;
        private Keys keySetCourt = Keys.Control | Keys.Alt | Keys.J, keyProtest = Keys.Control | Keys.Alt | Keys.P, keyBus = Keys.Control | Keys.Alt | Keys.B;

        // ---- state
        private List<Case> cases = new List<Case>();
        private int nextId = 1, nextSlow, nextSave, nextNews;
        private bool dirty, suspended;

        public JusticeScript()
        {
            LoadConfig();
            Load();
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += (s, e) => Shutdown();
            Log("INIT JusticeLS 1.0 cases=" + cases.Count + " court=" + court);
        }

        private void LoadConfig()
        {
            try
            {
                ScriptSettings c = ScriptSettings.Load(IniPath);
                enabled = c.GetValue("General", "Enabled", true);
                notify = c.GetValue("General", "Notifications", true);
                news = c.GetValue("General", "WeazelNews", true);
                pace = Math.Max(.05f, Math.Min(10f, c.GetValue<float>("Docket", "Pace", 1f, Inv)));
                arrestsPerDay = Math.Max(0f, c.GetValue<float>("Docket", "NotableArrestsPerDay", 3f, Inv));
                highPerMonth = Math.Max(0f, c.GetValue<float>("Docket", "BigCasesPerMonth", 3f, Inv));
                protestsOn = c.GetValue("Courthouse", "Protests", true);
                maxCrowd = Rules.Clamp(c.GetValue("Courthouse", "MaxCrowd", 14), 0, 30);
                maxPolice = Rules.Clamp(c.GetValue("Courthouse", "MaxPolice", 6), 0, 12);
                court = new Vector3(c.GetValue<float>("Courthouse", "X", court.X, Inv), c.GetValue<float>("Courthouse", "Y", court.Y, Inv), c.GetValue<float>("Courthouse", "Z", court.Z, Inv));
                courtHeading = c.GetValue<float>("Courthouse", "FacingHeading", float.NaN, Inv);
                busesOn = c.GetValue("Prison", "Buses", true);
                prison = new Vector3(c.GetValue<float>("Prison", "X", prison.X, Inv), c.GetValue<float>("Prison", "Y", prison.Y, Inv), c.GetValue<float>("Prison", "Z", prison.Z, Inv));
                warrantsOn = c.GetValue("Player", "Warrants", true);
                courtDatesOn = c.GetValue("Player", "CourtDates", true);
                sentencesOn = c.GetValue("Player", "Sentences", true);
            }
            catch (Exception ex) { Log("CONFIG_ERROR " + ex.Message); }
        }

        // ------------------------------------------------------------------ clock
        private static long Now()
        {
            return Rules.GameMinute(Function.Call<int>(Hash.GET_CLOCK_YEAR), Function.Call<int>(Hash.GET_CLOCK_MONTH) + 1,
                Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH), Function.Call<int>(Hash.GET_CLOCK_HOURS), Function.Call<int>(Hash.GET_CLOCK_MINUTES));
        }

        private static string When(long minute) { return Rules.ToDate(minute).ToString("MMM d HH:mm", Inv); }

        // ------------------------------------------------------------------ loop (logic twice a second, nothing heavy per frame)
        private void OnTick(object sender, EventArgs e)
        {
            if (!enabled) return;
            Ped me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            int now = Game.GameTime;
            if (now < nextSlow) return;
            nextSlow = now + 500;
            try
            {
                long minute = Now();
                PlayerTick(me, now, minute);   // tracks wanted episodes always; mission episodes are ignored inside
                if (Game.IsMissionActive || Function.Call<bool>(Hash.IS_CUTSCENE_ACTIVE))
                {
                    if (!suspended) { suspended = true; ClearScene(); ClearBuses(); Log("SUSPEND mission"); }
                    return;
                }
                suspended = false;
                DocketTick(me, minute);
                if (protestsOn) CourtTick(me, now, minute);
                if (busesOn) BusTick(me, now, minute);
                if (dirty && now >= nextSave) { nextSave = now + 5000; Save(); }
            }
            catch (Exception ex)
            {
                Log("TICK_ERROR " + ex.GetType().Name + " " + ex.Message + " @ " + ex.StackTrace);
                nextSlow = now + 3000;
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (!enabled) return;
            try
            {
                Ped me = Game.Player.Character;
                if (e.KeyData == keySetCourt) SetCourthouse(me);
                else if (e.KeyData == keyProtest) DemoProtest(Now());
                else if (e.KeyData == keyBus) DemoBus(me, Now());
            }
            catch (Exception ex) { Log("KEY_ERROR " + ex.Message); }
        }

        // Stand on the steps, face the doors, press the key: that building becomes the courthouse.
        private void SetCourthouse(Ped me)
        {
            court = me.Position;
            courtHeading = me.Heading + 180f;   // the crowd faces the doors, i.e. looks the way you look
            frontReady = false;
            ClearScene();
            try
            {
                ScriptSettings c = ScriptSettings.Load(IniPath);
                c.SetValue("Courthouse", "X", court.X.ToString("0.00", Inv));
                c.SetValue("Courthouse", "Y", court.Y.ToString("0.00", Inv));
                c.SetValue("Courthouse", "Z", court.Z.ToString("0.00", Inv));
                c.SetValue("Courthouse", "FacingHeading", courtHeading.ToString("0.0", Inv));
                c.Save();
            }
            catch (Exception ex) { Log("INI_SAVE_ERROR " + ex.Message); }
            GTA.UI.Notification.PostTicker("~b~Courthouse~s~ moved here (" + World.GetStreetName(court) + ").", false, false);
        }

        private void Shutdown()
        {
            try { ClearScene(); ClearBuses(); if (dirty) Save(); } catch { }
        }

        private void Tell(string text) { if (notify) GTA.UI.Notification.PostTicker(text, false, false); }

        // Weazel News on the phone feed, at most one every 20 s.
        private void News(string text)
        {
            if (!news || Game.GameTime < nextNews) return;
            nextNews = Game.GameTime + 20000;
            GTA.UI.Notification.PostTicker("~r~WEAZEL NEWS~s~ " + text, false, false);
        }

        // ------------------------------------------------------------------ save
        private void Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return;
                cases = Rules.Parse(File.ReadAllText(SavePath));
                foreach (Case c in cases) nextId = Math.Max(nextId, c.Id + 1);
            }
            catch (Exception ex)
            {
                Log("LOAD_ERROR " + ex.Message);
                try { File.Copy(SavePath, SavePath + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv), true); } catch { }
            }
        }

        private void Save()
        {
            try
            {
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, Rules.Serialize(cases));
                if (File.Exists(SavePath)) File.Replace(tmp, SavePath, null); else File.Move(tmp, SavePath);
                dirty = false;
            }
            catch (Exception ex) { Log("SAVE_ERROR " + ex.Message); }
        }

        // ------------------------------------------------------------------ spawning (everything we create is ours to delete)
        private Ped SpawnPed(string model, Vector3 pos, float heading)
        {
            Model m = new Model(model);
            if (!m.IsInCdImage || !m.Request(800)) { m.MarkAsNoLongerNeeded(); return null; }
            Ped p = Ped.Create(m, pos, heading);
            m.MarkAsNoLongerNeeded();
            if (p == null || !p.Exists()) return null;
            p.IsPersistent = true;
            return p;
        }

        private Vehicle SpawnCar(string model, Vector3 pos, float heading)
        {
            Model m = new Model(model);
            if (!m.IsInCdImage || !m.Request(1000)) { m.MarkAsNoLongerNeeded(); return null; }
            Vehicle v = Vehicle.Create(m, pos, heading);
            m.MarkAsNoLongerNeeded();
            if (v == null || !v.Exists()) return null;
            v.IsPersistent = true;
            Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, v, 5f);
            return v;
        }

        private Prop SpawnProp(string model, Vector3 pos, float heading)
        {
            Model m = new Model(model);
            if (!m.IsInCdImage || !m.Request(800)) { m.MarkAsNoLongerNeeded(); return null; }
            Prop p = Prop.Create(m, pos, false, true);
            m.MarkAsNoLongerNeeded();
            if (p == null || !p.Exists()) return null;
            p.Heading = heading;
            p.IsPositionFrozen = true;
            p.IsPersistent = true;
            return p;
        }

        private static void Scenario(Ped p, string name)
        {
            if (p != null && p.Exists()) Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p, name, 0, true);
        }

        private static void Speak(Ped p, string line, bool shout)
        {
            if (!string.IsNullOrEmpty(line) && p != null && p.Exists() && !p.IsDead) Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, p, line, shout ? "SPEECH_PARAMS_FORCE_SHOUTED" : "SPEECH_PARAMS_FORCE_NORMAL", 0);
        }

        private static void Drop(List<Entity> list)
        {
            foreach (Entity e in list)
                if (e != null && e.Exists()) { e.IsPersistent = false; e.Delete(); }
            list.Clear();
        }

        private static float Ground(Vector3 p)
        {
            float z;
            return World.GetGroundHeight(p + new Vector3(0f, 0f, 3f), out z, GetGroundHeightMode.Normal) ? z : p.Z;
        }

        private static Vector3 OnGround(Vector3 p) { p.Z = Ground(p); return p; }

        private static Vector3 Dir(float h) { double r = h * Math.PI / 180.0; return new Vector3((float)-Math.Sin(r), (float)Math.Cos(r), 0f); }

        private static float HeadingOf(Vector3 d) { return (float)(Math.Atan2(-d.X, d.Y) * 180.0 / Math.PI); }

        private static float Flat(Vector3 a, Vector3 b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        private static void Log(string line)
        {
            try
            {
                FileInfo fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 1024 * 1024) File.Delete(LogPath);
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss", Inv) + " " + line + Environment.NewLine);
            }
            catch { }
        }
    }
}
