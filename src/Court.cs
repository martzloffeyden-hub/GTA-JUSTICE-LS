using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace JusticeLS
{
    // The courthouse steps. Ordinary days: lawyers on the phone, a deputy at the door. Big-trial days: press vans,
    // a police line with barriers, and the street: a vigil march with candles for a victim, a rally with signs
    // and a petition table, a cortege walking in from down the street, two camps facing each other across the line.
    // After a verdict: joy, or anger - flares, whistles, a black bloc fringe smashing car windows, three dispersal
    // orders (PC 409), tear gas, the crowd scatters and a few are arrested (they get cases of their own).
    // Iris Xe budget: built only within 260 m, MaxCrowd protesters, MaxPolice officers, logic every 0.5 s.
    public sealed partial class JusticeScript
    {
        private readonly List<Entity> scene = new List<Entity>();
        private readonly List<Ped> crowd = new List<Ped>(), line = new List<Ped>(), bloc = new List<Ped>();
        private readonly HashSet<int> protesters = new HashSet<int>();
        private readonly List<int> fx = new List<int>();
        private string sceneKey = "";
        private Case sceneCase;
        private Mood sceneMood;
        private Vector3 front;
        private bool frontReady;
        private int nextChant, nextBloc, orders, nextOrder, marchUntil, dispersedAt;
        private long dispersedDay = -1;

        private static readonly string[] CrowdModels = { "a_m_y_hipster_01", "a_f_y_hipster_01", "a_m_y_hipster_02", "a_f_y_hipster_02", "a_m_m_eastsa_01", "a_f_m_eastsa_01", "a_m_y_stbla_01", "a_f_y_eastsa_03", "a_m_m_afriamer_01", "a_m_y_latino_01", "a_f_m_downtown_01", "a_m_m_skater_01" };
        private static readonly string[] SignModels = { "prop_cs_protest_sign_01", "prop_cs_protest_sign_02", "prop_cs_protest_sign_03", "prop_cs_protest_sign_04a", "prop_protest_sign_01" };

        // Which way the steps face: the side with open space (shortest wall hit = the building behind).
        private void FindFront()
        {
            frontReady = true;
            if (!float.IsNaN(courtHeading)) { front = Dir(courtHeading + 180f); return; }
            float best = float.MaxValue;
            Vector3 wall = Dir(0f);
            Ped me = Game.Player.Character;
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Dir(i * 30f);
                RaycastResult r = World.Raycast(court + new Vector3(0f, 0f, 1.5f), court + new Vector3(0f, 0f, 1.5f) + d * 40f, IntersectFlags.Map, me);
                float dist = r.DidHit ? Flat(r.HitPosition, court) : 40f;
                if (dist < best) { best = dist; wall = d; }
            }
            front = -wall;
        }

        // Steps-relative position: 'out' metres away from the doors, 'side' metres along the facade.
        private Vector3 Spot(float outward, float side)
        {
            Vector3 right = new Vector3(front.Y, -front.X, 0f);
            return OnGround(court + front * outward + right * side);
        }

        // ------------------------------------------------------------------ the scene
        private void CourtTick(Ped me, int now, long minute)
        {
            float dist = Flat(me.Position, court);
            if (dist > 340f) { if (sceneKey.Length > 0) ClearScene(); return; }
            if (dist > 260f) return;
            if (!frontReady) FindFront();

            Case big = null;
            int size = 0;
            foreach (Case c in cases)
            {
                int s = Rules.CrowdSize(c, minute, maxCrowd);
                if (s > size) { size = s; big = c; }
            }
            if (dispersedDay == minute / Rules.Day)
            {
                if (now - dispersedAt < 60000) return;   // let them run off before anything is removed
                size = 0;                               // dispersed: the street stays empty today
            }
            bool session = Rules.InSession(minute);
            Mood mood = big == null ? Mood.Quiet : Rules.MoodOf(big, Rules.JustDecided(big, minute));
            string key = (session ? "S" : "-") + (big == null ? "0" : big.Id + ":" + size);
            if (key != sceneKey) { ClearScene(); BuildScene(me, big, size, mood, session); sceneKey = key; }
            else if (big != null && mood != sceneMood) Retask(mood);
            if (big != null) Street(me, now, minute);
        }

        private void BuildScene(Ped me, Case big, int size, Mood mood, bool session)
        {
            sceneCase = big;
            sceneMood = mood;
            orders = 0;
            if (protesters.Count > 500) protesters.Clear();
            float faceDoors = HeadingOf(-front);
            if (session)
            {
                Ped deputy = SpawnPed("s_m_y_sheriff_01", Spot(1.5f, 2.5f), HeadingOf(front));
                Scenario(deputy, "WORLD_HUMAN_COP_IDLES"); Keep(deputy);
                string[] lawyers = { "a_m_y_business_01", "a_f_y_business_01", "a_m_y_business_02" };
                string[] jobs = { "WORLD_HUMAN_STAND_MOBILE", "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_STAND_MOBILE" };
                for (int i = 0; i < 3; i++) { Ped p = SpawnPed(lawyers[i], Spot(5f + i, -6f + i * 5f), rng.Next(360)); Scenario(p, jobs[i]); Keep(p); }
            }
            if (big == null || size <= 0) return;

            // Press: Weazel van and two camera crews.
            Keep(SpawnCar("rumpo", Spot(22f, -14f), HeadingOf(new Vector3(front.Y, -front.X, 0f))));
            for (int i = 0; i < 2; i++) { Ped cam = SpawnPed("a_m_y_hipster_02", Spot(7f, -9f + i * 18f), faceDoors); Scenario(cam, i == 0 ? "WORLD_HUMAN_PAPARAZZI" : "WORLD_HUMAN_MOBILE_FILM_SHOCKING"); Keep(cam); }

            // Police line in front of the doors, behind barriers.
            for (float s = -7.5f; s <= 7.6f; s += 2.5f) Keep(SpawnProp("prop_barrier_work06a", Spot(5f, s), HeadingOf(front)));
            int cops = Math.Min(maxPolice, 2 + size / 3);
            for (int i = 0; i < cops; i++)
            {
                Ped cop = SpawnPed(i % 3 == 2 ? "s_m_y_sheriff_01" : "s_m_y_cop_01", Spot(3.6f, -6f + 12f * i / Math.Max(1, cops - 1)), HeadingOf(front));
                if (cop == null) continue;
                cop.BlockPermanentEvents = true;
                Scenario(cop, "WORLD_HUMAN_COP_IDLES");
                line.Add(cop); Keep(cop);
            }
            if (mood == Mood.Tense || size >= maxCrowd) Keep(SpawnCar("riot", Spot(18f, 16f), HeadingOf(new Vector3(-front.Y, front.X, 0f))));

            // Street furniture of the movement.
            if (mood == Mood.Vigil)
                for (int i = 0; i < 6; i++) Keep(SpawnProp("prop_mem_candle_0" + (1 + i % 6), Spot(6.2f, -4f + i * 1.6f), 0f));
            if (mood == Mood.Rally || mood == Mood.March)
            {
                Keep(SpawnProp("prop_protest_table_01", Spot(12f, 11f), faceDoors));
                for (int i = 0; i < 3; i++) Keep(SpawnProp(SignModels[i % SignModels.Length], Spot(6.4f, -9f + i * 9f), faceDoors + 180f));
            }

            // The crowd. Two camps when the city is split, the line between them.
            bool march = mood == Mood.March && Flat(me.Position, court) > 60f;
            for (int i = 0; i < size; i++)
            {
                bool sideB = big.Feel == Feel.Both && i % 5 >= 3;
                float side = sideB ? 9f + (i % 3) * 1.6f : -9f + (i % 7) * 2.2f;
                Vector3 slot = Spot(8.5f + (i / 7) * 1.8f + (float)rng.NextDouble(), side);
                Vector3 start = march ? Spot(70f + i * .8f, -30f) : slot;
                Ped p = SpawnPed(CrowdModels[rng.Next(CrowdModels.Length)], start, faceDoors + rng.Next(-20, 20));
                if (p == null) continue;
                crowd.Add(p); protesters.Add(p.Handle); Keep(p);
                if (march) Function.Call(Hash.TASK_GO_STRAIGHT_TO_COORD, p, slot.X, slot.Y, slot.Z, 1f, 60000, faceDoors, .5f);   // cortege walking in
                else Act(p, mood, i);
            }
            marchUntil = march ? Game.GameTime + 60000 : 0;
            if (mood == Mood.Tense) StartTension();
            string[] sl = Rules.Slogans(big, mood);
            Tell("~y~At the courthouse~s~: " + Rules.Who(big) + " (" + Rules.Label(big.Off) + "). " + sl[0]);
            Log("SCENE " + mood + " size=" + size + " case #" + big.Id);
        }

        private void Act(Ped p, Mood mood, int i)
        {
            switch (mood)
            {
                case Mood.Vigil: Scenario(p, i % 4 == 0 ? "WORLD_HUMAN_BUM_FREEWAY" : "WORLD_HUMAN_STAND_IMPATIENT"); break;   // silent, portraits held up
                case Mood.Celebration: Scenario(p, "WORLD_HUMAN_CHEERING"); break;
                case Mood.Tense: Scenario(p, i % 3 == 0 ? "WORLD_HUMAN_BUM_FREEWAY" : "WORLD_HUMAN_STAND_IMPATIENT"); break;
                default: Scenario(p, i % 2 == 0 ? "WORLD_HUMAN_BUM_FREEWAY" : "WORLD_HUMAN_CHEERING"); break;   // signs and chanting
            }
        }

        // A verdict changes the mood of the same people.
        private void Retask(Mood mood)
        {
            sceneMood = mood;
            for (int i = 0; i < crowd.Count; i++) if (crowd[i].Exists() && !crowd[i].IsDead) { crowd[i].Task.ClearAll(); Act(crowd[i], mood, i); }
            Speak(crowd.Count > 0 ? crowd[0] : null, mood == Mood.Celebration ? "GENERIC_CHEER" : "GENERIC_CURSE_HIGH", true);
            if (mood == Mood.Tense) StartTension();
            if (sceneCase != null) Tell("~y~Verdict~s~: " + Rules.Slogans(sceneCase, mood)[0]);
        }

        // ------------------------------------------------------------------ anger
        private void StartTension()
        {
            // Flares and a black bloc fringe at the back of the crowd.
            Fx("exp_grd_flare", Spot(10f, -4f));
            Fx("exp_grd_flare", Spot(11f, 5f));
            for (int i = 0; i < crowd.Count && bloc.Count < 3; i += 4) bloc.Add(crowd[i]);
            nextBloc = Game.GameTime + 15000;
            nextOrder = Game.GameTime + 40000;
        }

        private void Street(Ped me, int now, long minute)
        {
            if (marchUntil != 0 && now >= marchUntil) { marchUntil = 0; Retask(sceneMood); }   // the cortege has arrived
            bool near = Flat(me.Position, court) < 90f;
            if (sceneCase != null && near && now >= nextChant && crowd.Count > 0)
            {
                nextChant = now + 14000 + rng.Next(8000);
                string[] sl = Rules.Slogans(sceneCase, sceneMood);
                GTA.UI.Screen.ShowSubtitle("~y~Crowd~s~: " + sl[rng.Next(sl.Length)], 5000);
                Ped who = crowd[rng.Next(crowd.Count)];
                Speak(who, sceneMood == Mood.Tense ? (rng.NextDouble() < .5 ? "GENERIC_INSULT_HIGH" : "GENERIC_CURSE_HIGH") : sceneMood == Mood.Vigil ? "" : "GENERIC_CHEER", true);
            }
            if (sceneMood != Mood.Tense) return;

            // Black bloc: car windows along the street (never yours).
            if (now >= nextBloc && bloc.Count > 0)
            {
                nextBloc = now + 18000 + rng.Next(12000);
                Vehicle mine = me.CurrentVehicle, last = Game.Player.LastVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(court, 45f))
                {
                    if (v == null || !v.Exists() || v.IsPersistent || v.Driver != null) continue;
                    if ((mine != null && mine.Handle == v.Handle) || (last != null && last.Handle == v.Handle)) continue;
                    Function.Call(Hash.SMASH_VEHICLE_WINDOW, v, rng.Next(4));
                    Function.Call(Hash.START_VEHICLE_ALARM, v);
                    break;
                }
            }

            // PC 409: three dispersal orders by loudspeaker, then tear gas and arrests.
            if (now < nextOrder || line.Count == 0) return;
            nextOrder = now + 25000;
            Ped boss = line[0];
            if (orders < Rules.Orders)
            {
                orders++;
                Speak(boss, "CLEAR_AREA_MEGAPHONE", true);
                GTA.UI.Screen.ShowSubtitle("~b~LSPD~s~: This is an unlawful assembly (PC 409). Disperse immediately. " + (orders == 1 ? "First" : orders == 2 ? "Second" : "Final") + " warning.", 7000);
                return;
            }
            Disperse(minute);
        }

        private void Disperse(long minute)
        {
            for (int i = 0; i < 3; i++) Fx("exp_grd_bzgas_smoke", Spot(9f + i * 2f, -5f + i * 5f));   // gas: a cloud for the scene, harmless to you
            int arrests = 0;
            foreach (Ped p in crowd)
            {
                if (!p.Exists() || p.IsDead) continue;
                Vector3 c = court;
                if (arrests < 2 && bloc.Contains(p) && line.Count > arrests && line[arrests].Exists())
                {
                    Function.Call(Hash.TASK_ARREST_PED, line[arrests], p);   // they become cases of their own
                    arrests++;
                    continue;
                }
                Function.Call(Hash.TASK_SMART_FLEE_COORD, p, c.X, c.Y, c.Z, 120f, 30000, false, false);
            }
            dispersedDay = minute / Rules.Day;
            dispersedAt = Game.GameTime;
            Tell("~b~LSPD~s~: tear gas, the crowd is dispersed. " + arrests + " arrest(s).");
            Log("SCENE dispersed, arrests=" + arrests);
        }

        private void Fx(string name, Vector3 at)
        {
            Function.Call(Hash.REQUEST_NAMED_PTFX_ASSET, "core");
            if (!Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED, "core")) return;
            Function.Call(Hash.USE_PARTICLE_FX_ASSET, "core");
            int h = Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_AT_COORD, name, at.X, at.Y, at.Z, 0f, 0f, 0f, 1f, false, false, false, false);
            if (h != 0) fx.Add(h);
        }

        private void Keep(Entity e) { if (e != null) scene.Add(e); }

        private void ClearScene()
        {
            foreach (int h in fx) Function.Call(Hash.STOP_PARTICLE_FX_LOOPED, h, false);
            fx.Clear();
            // Peds being arrested are left to the police (released, not deleted).
            for (int i = scene.Count - 1; i >= 0; i--)
            {
                Ped p = scene[i] as Ped;
                if (p != null && p.Exists() && (Function.Call<bool>(Hash.IS_PED_CUFFED, p) || Function.Call<bool>(Hash.IS_PED_BEING_ARRESTED, p))) { p.MarkAsNoLongerNeeded(); scene.RemoveAt(i); }
            }
            Drop(scene);
            crowd.Clear(); line.Clear(); bloc.Clear();
            sceneKey = "";
            sceneCase = null;
        }

        private void DemoProtest(long minute)
        {
            Case h = cases.Find(c => c.High && c.Stage == Stage.Trial) ?? NewCase(minute, Offense.Homicide, true, null);
            h.Stage = Stage.Trial;
            if (h.TrialDays < 2) h.TrialDays = 6;
            h.DayOfTrial = h.TrialDays - 1;
            h.Next = Rules.InSession(minute) ? minute + 30 : Rules.AfterCourtDays(minute, 1, 9 * 60);   // verdict in half an hour of game time
            dispersedDay = -1;
            dirty = true;
            GTA.UI.Notification.PostTicker("~y~Demo~s~: verdict " + (Rules.InSession(minute) ? "in 30 min" : "on " + When(h.Next) + " (the court is closed)") + " for " + Rules.Who(h) + ". Courthouse: " + World.GetStreetName(court) + ".", false, false);
        }
    }
}
