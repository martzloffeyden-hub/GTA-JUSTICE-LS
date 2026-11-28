using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace JusticeLS
{
    // The docket: every arrest becomes a case that goes through the real California steps, hearing after hearing,
    // whether you are there or not. Your own crimes stay on file: escape the police and a warrant waits for you;
    // get arrested and you have a court date to keep.
    public sealed partial class JusticeScript
    {
        private readonly HashSet<int> seenArrests = new HashSet<int>();
        private long lastDocket = -1;
        private int nextArrestScan;

        // ---- your wanted episode
        private int episodeStars;
        private bool episodeBusted, episodeMission;
        private long episodeStart;
        private string episodeOutfit = "";
        private int nextRecognize;

        // ------------------------------------------------------------------ docket
        private void DocketTick(Ped me, long minute)
        {
            if (cases.Count == 0 && lastDocket < 0) Seed(minute);
            long elapsed = lastDocket < 0 ? 0 : minute - lastDocket;
            if (elapsed < 0 || elapsed > 30 * Rules.Day) elapsed = 0;   // save loaded or clock changed
            lastDocket = minute;
            if (elapsed > 0)
            {
                if (rng.NextDouble() < arrestsPerDay * elapsed / Rules.Day) NewCase(minute, Rules.StreetArrest(rng.NextDouble()), false, null);
                if (rng.NextDouble() < highPerMonth / 30.0 * elapsed / Rules.Day) NewCase(minute, Offense.Homicide, true, null);
            }

            int done = 0;
            bool nearCourt = Flat(me.Position, court) < 300f;
            for (int i = 0; i < cases.Count && done < 6; i++)
            {
                Case c = cases[i];
                if (c.Player || c.Stage == Stage.Closed || c.Stage == Stage.Warrant || minute < c.Next) continue;
                if (c.Stage != Stage.Prison && !Rules.InSession(minute)) continue;   // hearings only happen while the court sits
                string line = Rules.Advance(c, minute, pace, rng.NextDouble(), rng.NextDouble(), rng.NextDouble());
                dirty = true;
                done++;
                if (line.Length == 0) continue;
                Log("CASE #" + c.Id + " " + c.Name + " " + c.Off + " -> " + c.Stage + ": " + line);
                if (c.High) News(Rules.Who(c) + " (" + Rules.Label(c.Off) + "): " + line + ".");
                else if (nearCourt && rng.NextDouble() < .3) Tell("~b~Court~s~: " + c.Name + ", " + Rules.Label(c.Off) + " - " + line + ".");
            }
            if (minute % 60 == 0) Prune(minute);
            if (courtDatesOn) PlayerDocket(me, minute);
        }

        private Case NewCase(long minute, Offense off, bool high, string name)
        {
            Case c = new Case { Id = nextId++, Name = name ?? Rules.Name(rng.NextDouble(), rng.NextDouble()), Off = off, Evidence = 40 + rng.Next(55) };
            if (high) Rules.MakeHigh(c, rng.NextDouble(), rng.NextDouble());
            Rules.Open(c, minute, rng.NextDouble());
            cases.Add(c);
            dirty = true;
            Log("ARREST #" + c.Id + " " + c.Name + " " + c.Off + (high ? " HIGH" : "") + " next " + When(c.Next));
            if (high) News("Arrest of " + Rules.Who(c) + ": " + Rules.Label(c.Off) + ". First hearing on " + When(c.Next) + ".");
            return c;
        }

        // A court is never empty: the docket starts with a backlog, including two trials that open this week.
        private void Seed(long minute)
        {
            for (int i = 0; i < 16; i++)
            {
                Case c = NewCase(minute - rng.Next(1, 40) * Rules.Day, Rules.StreetArrest(rng.NextDouble()), false, null);
                int steps = rng.Next(0, 3);
                for (int s = 0; s < steps && c.Stage != Stage.Closed; s++) Rules.Advance(c, c.Next, pace, rng.NextDouble(), rng.NextDouble(), rng.NextDouble());
                if (c.Next < minute && c.Stage != Stage.Closed && c.Stage != Stage.Prison) c.Next = Rules.AfterCourtDays(minute, 1 + rng.Next(5), 9 * 60);
            }
            for (int i = 0; i < 2; i++)
            {
                Case h = new Case { Id = nextId++, Name = Rules.Name(rng.NextDouble(), rng.NextDouble()) };
                Rules.MakeHigh(h, i == 0 ? rng.NextDouble() * .3 : .3 + rng.NextDouble() * .7, rng.NextDouble());
                Rules.Open(h, minute - 70 * Rules.Day, rng.NextDouble());
                h.Stage = Stage.Trial;
                h.TrialDays = 6 + rng.Next(6);
                h.DayOfTrial = i == 0 ? h.TrialDays - 2 : 0;   // one verdict this week
                h.Next = Rules.AfterCourtDays(minute, 1 + i * 2, 9 * 60);
                cases.Add(h);
            }
            dirty = true;
            Log("SEED " + cases.Count + " cases");
        }

        private void Prune(long minute)
        {
            int before = cases.Count;
            cases.RemoveAll(c => !c.Player && c.Stage == Stage.Closed && minute - c.Next > 30 * Rules.Day);
            while (cases.Count > 160)
            {
                int k = cases.FindIndex(c => !c.Player && !c.High);
                if (k < 0) break;
                cases.RemoveAt(k);
            }
            if (cases.Count != before) dirty = true;
        }

        // ------------------------------------------------------------------ arrests you witness
        // Peds cuffed by the police near you (vanilla police, other mods, the protest line) get a case.
        private void WatchArrests(Ped me, int now, long minute)
        {
            if (now < nextArrestScan) return;
            nextArrestScan = now + 2000;
            foreach (Ped p in World.GetNearbyPeds(me.Position, 60f))
            {
                if (p == null || !p.Exists() || p.IsPlayer || p.IsDead || !p.IsHuman || seenArrests.Contains(p.Handle)) continue;
                if (!Function.Call<bool>(Hash.IS_PED_CUFFED, p) && !Function.Call<bool>(Hash.IS_PED_BEING_ARRESTED, p)) continue;
                if (seenArrests.Count > 500) seenArrests.Clear();
                seenArrests.Add(p.Handle);
                Offense off = protesters.Contains(p.Handle) ? (rng.NextDouble() < .6 ? Offense.UnlawfulAssembly : Offense.Vandalism) : Rules.StreetArrest(rng.NextDouble());
                Case c = NewCase(minute, off, false, null);
                Tell("~b~Arrest~s~: " + c.Name + ", " + Rules.Label(off) + ". Before the judge on " + When(c.Next) + (c.Custody ? " (in custody)" : " (released on a summons)") + ".");
            }
        }

        // ------------------------------------------------------------------ you
        private Case Mine(Stage s) { return cases.Find(c => c.Player && c.Stage == s); }

        private void PlayerTick(Ped me, int now, long minute)
        {
            int stars = Game.Player.Wanted.WantedLevel;
            bool mission = Game.IsMissionActive;
            if (stars > 0)
            {
                if (episodeStars == 0) { episodeStart = minute; episodeOutfit = Outfit(me); episodeBusted = false; episodeMission = false; }
                episodeStars = Math.Max(episodeStars, stars);
                if (mission) episodeMission = true;
                if (Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true)) episodeBusted = true;
            }
            else if (episodeStars > 0)
            {
                if (!episodeMission && warrantsOn) EndEpisode(me, minute);
                episodeStars = 0;
            }
            if (!mission)
            {
                WatchArrests(me, now, minute);
                if (warrantsOn && stars == 0) Recognition(me, now, minute);
            }
            Case w = cases.Find(c => c.Player && Rules.WarrantActive(c, minute));
            AppDomain.CurrentDomain.SetData("Justice.Warrant", w == null ? 0 : w.Stars);   // read by Road Law LS
        }

        // Clothes on (torso, legs, shoes, hair): what witnesses describe.
        private static string Outfit(Ped me)
        {
            return Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, 11) + "/" + Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, 4) + "/" +
                   Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, 6) + "/" + Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, 2);
        }

        private void EndEpisode(Ped me, long minute)
        {
            Case open = cases.Find(c => c.Player && (c.Stage == Stage.Warrant || (c.Stage != Stage.Closed && c.Stage != Stage.Prison)));
            if (episodeBusted && !me.IsDead)
            {
                // Booked, then out on bail (a bail agent keeps 10 %) with a court date.
                Case c = open ?? new Case { Id = nextId++, Name = "you", Player = true };
                if (open == null) cases.Add(c);
                c.Off = Rules.OffenseForStars(Math.Max(episodeStars, c.Stars));
                c.Evidence = 50 + Math.Min(45, episodeStars * 10);
                Rules.Open(c, minute, 1.0);
                c.Custody = false;
                c.Player = true;
                int fee = Rules.Bail(c.Off) / 10;
                if (fee > 0) Game.Player.Money = Math.Max(0, Game.Player.Money - fee);
                dirty = true;
                Tell("~b~Charged~s~: " + Rules.Label(c.Off) + (fee > 0 ? ". Bail posted through a bondsman (-$" + fee + ")" : ". Released on a summons") + ". Court appearance on " + When(c.Next) + " at the courthouse.");
                Log("PLAYER_ARRESTED " + c.Off + " court " + When(c.Next));
                return;
            }
            if (me.IsDead) return;
            // Got away: the case stays open as a warrant.
            if (open != null && open.Stage == Stage.Warrant) { open.Stars = Math.Max(open.Stars, episodeStars); open.Arrested = minute; open.Outfit = episodeOutfit; }
            else cases.Add(new Case { Id = nextId++, Name = "you", Player = true, Stage = Stage.Warrant, Stars = episodeStars, Arrested = minute, Off = Rules.OffenseForStars(episodeStars), Outfit = episodeOutfit });
            dirty = true;
            int days = Rules.WarrantDays(episodeStars);
            Tell("~o~Case opened~s~: the facts do not go away. Arrest warrant " + (days == 0 ? "until you are arrested" : "for " + days + " days") + ". A patrol may recognize you (change clothes).");
            Log("PLAYER_WARRANT stars=" + episodeStars);
        }

        // A patrol officer who keeps you in view may recognize you from the description.
        private void Recognition(Ped me, int now, long minute)
        {
            if (now < nextRecognize) return;
            nextRecognize = now + 1000;
            Case w = cases.Find(c => c.Player && Rules.WarrantActive(c, minute));
            if (w == null) return;
            bool same = Outfit(me) == w.Outfit;
            double best = 0;
            foreach (Ped p in World.GetNearbyPeds(me.Position, 30f))
            {
                if (p == null || !p.Exists() || p.IsDead || p.PedType != PedType.Cop || p.IsPersistent) continue;
                Vector3 to = me.Position - p.Position;
                if (Vector3.Dot(p.ForwardVector, to) < .5f * to.Length()) continue;   // looking your way
                if (!Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, p, me, 17)) continue;
                best = Math.Max(best, Rules.RecognizePerSecond(w.Stars, (minute - w.Arrested) / (double)Rules.Day, same, to.Length()));
            }
            if (best <= 0 || rng.NextDouble() >= best) return;
            int stars = Math.Min(3, Math.Max(1, w.Stars));
            Game.Player.Wanted.SetWantedLevel(stars, false);
            Game.Player.Wanted.ApplyWantedLevelChangeNow(false);
            Tell("~r~Recognized~s~: an officer identified you, arrest warrant in effect.");
            Log("PLAYER_RECOGNIZED stars=" + stars);
        }

        // Your court date: be on the steps during the hearing window, or a bench warrant follows (PC 1320).
        private void PlayerDocket(Ped me, long minute)
        {
            Case c = cases.Find(x => x.Player && x.Stage != Stage.Closed && x.Stage != Stage.Warrant && x.Stage != Stage.Prison);
            if (c == null) return;
            if (minute < c.Next) return;
            if (minute > c.Next + 8 * 60)
            {
                c.Stage = Stage.Warrant; c.Stars = Math.Max(2, c.Stars); c.Arrested = minute; c.Outfit = Outfit(me);
                dirty = true;
                Tell("~r~Failure to appear~s~: the judge issued an arrest warrant (PC 1320).");
                Log("PLAYER_FTA");
                return;
            }
            if (Flat(me.Position, court) > 40f || me.IsInVehicle()) return;
            Hearing(me, c, minute);
        }

        private void Hearing(Ped me, Case c, long minute)
        {
            Function.Call(Hash.DO_SCREEN_FADE_OUT, 800);
            Wait(1000);
            string line = Rules.Advance(c, minute, pace, rng.NextDouble(), rng.NextDouble(), rng.NextDouble());
            string extra = "";
            if (c.Outcome == Outcome.Guilty || c.Outcome == Outcome.Plea)
            {
                // Your sentence stays playable: a fine, and for a felony 48 h of county jail instead of years.
                line = c.Outcome == Outcome.Plea ? "you plead guilty" : "the jury finds you guilty";
                int fine = Rules.PlayerFine(c.Off);
                Game.Player.Money = Math.Max(0, Game.Player.Money - fine);
                extra = " Fine -$" + fine + ".";
                c.Stage = Stage.Closed;
                c.Custody = false;
                int hours = sentencesOn ? Rules.PlayerJailHours(c) : 0;
                if (hours > 0)
                {
                    Function.Call(Hash.ADD_TO_CLOCK_TIME, hours, 0, 0);
                    Vector3 gate = OnGround(prison);
                    Function.Call(Hash.SET_ENTITY_COORDS, me, gate.X, gate.Y, gate.Z, false, false, false, true);
                    extra += " " + hours + " h in custody, released at Bolingbroke.";
                }
            }
            dirty = true;
            Wait(600);
            Function.Call(Hash.DO_SCREEN_FADE_IN, 1200);
            GTA.UI.Notification.PostTicker("~b~Hearing~s~ (" + Rules.Label(c.Off) + "): " + line + "." + extra + (c.Stage == Stage.Trial ? " Next hearing on " + When(c.Next) + "." : ""), true, false);
            Log("PLAYER_HEARING " + line + extra);
        }
    }
}
