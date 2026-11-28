// JUSTICE LS - pure rules (no GTA reference, unit tested by tests\JusticeTests.cs).
// California criminal procedure: arraignment within 48 h (PC 825), preliminary hearing within 10 court days
// (PC 859b), trial within 60 days for felonies / 30-45 for misdemeanors (PC 1382), sentencing ~20 days after
// verdict (PC 1191), most cases settled by plea, bench warrant for failure to appear (PC 1320),
// unlawful assembly and dispersal order (PC 407/409, LAPD crowd-control practice).
// Protests add a French-style street repertoire: silent vigil (marche blanche), rally, march, black bloc fringe,
// dispersal orders, kettling, tear gas.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace JusticeLS
{
    public enum Offense
    {
        PettyTheft, Burglary, CarTheft, Robbery, Assault, AssaultDeadlyWeapon, Dui, DrugPossession, DrugSales,
        Vandalism, UnlawfulAssembly, Homicide, PoliceShooting, Corruption, Fraud, Evading
    }

    public enum Stage { Arrested, Arraigned, Prelim, Trial, Sentencing, Prison, Closed, Warrant }

    // Public feeling around a case: who comes to the courthouse steps.
    public enum Feel { None, Support, Anger, Both }

    public enum Outcome { Pending, Plea, Guilty, Acquitted, Dismissed, Hung }

    public enum Mood { Quiet, Vigil, Rally, March, Tense, Celebration }

    public sealed class Case
    {
        public int Id;
        public string Name = "";
        public Offense Off;
        public Stage Stage;
        public Feel Feel;
        public Outcome Outcome;
        public bool Player, Custody, High;
        public long Arrested, Next, Release, DecidedAt;
        public int Evidence, TrialDays, DayOfTrial, SentenceDays, Stars;
        public string Outfit = "";
    }

    public static class Rules
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const long Day = 1440;

        // ------------------------------------------------------------------ calendar
        public static long GameMinute(int year, int month, int day, int hour, int minute)
        {
            int y = Clamp(year, 1, 9000), mo = Clamp(month, 1, 12);
            return new DateTime(y, mo, Clamp(day, 1, DateTime.DaysInMonth(y, mo))).Ticks / TimeSpan.TicksPerMinute + Clamp(hour, 0, 23) * 60 + Clamp(minute, 0, 59);
        }

        public static DateTime ToDate(long minute) { return new DateTime(Math.Max(0, minute) * TimeSpan.TicksPerMinute); }

        public static bool CourtDay(DayOfWeek d) { return d != DayOfWeek.Saturday && d != DayOfWeek.Sunday; }

        // Courts sit 8:30-16:30 on weekdays.
        public static bool InSession(long minute)
        {
            DateTime t = ToDate(minute);
            int m = t.Hour * 60 + t.Minute;
            return CourtDay(t.DayOfWeek) && m >= 8 * 60 + 30 && m < 16 * 60 + 30;
        }

        // The court day 'days' court days after the day of 'from', at the given minute of day.
        public static long AfterCourtDays(long from, int days, int minuteOfDay)
        {
            long t = from - from % Day;
            int left = Math.Max(1, days), guard = 0;
            while (guard++ < 4000)
            {
                t += Day;
                if (CourtDay(ToDate(t).DayOfWeek) && --left <= 0) break;
            }
            return t + minuteOfDay;
        }

        // Calendar days scaled by the pace setting, landing on a court day at 9:00.
        public static long AfterDays(long from, double days, double pace)
        {
            long t = from + (long)(Math.Max(0, days) * Math.Max(.05, pace) * Day);
            return AfterCourtDays(t - Day, 1, 9 * 60);
        }

        public static bool SameDay(long a, long b) { return a / Day == b / Day; }

        // ------------------------------------------------------------------ offenses
        public static bool Felony(Offense o)
        {
            switch (o)
            {
                case Offense.PettyTheft: case Offense.Dui: case Offense.DrugPossession: case Offense.UnlawfulAssembly: case Offense.Assault: return false;
                default: return true;
            }
        }

        public static string Label(Offense o)
        {
            switch (o)
            {
                case Offense.PettyTheft: return "petty theft (PC 484)";
                case Offense.Burglary: return "burglary (PC 459)";
                case Offense.CarTheft: return "vehicle theft (VC 10851)";
                case Offense.Robbery: return "armed robbery (PC 211)";
                case Offense.Assault: return "assault (PC 242)";
                case Offense.AssaultDeadlyWeapon: return "assault with a deadly weapon (PC 245)";
                case Offense.Dui: return "driving under the influence (VC 23152)";
                case Offense.DrugPossession: return "drug possession (HS 11350)";
                case Offense.DrugSales: return "drug sales (HS 11352)";
                case Offense.Vandalism: return "vandalism (PC 594)";
                case Offense.UnlawfulAssembly: return "unlawful assembly (PC 409)";
                case Offense.Homicide: return "homicide (PC 187)";
                case Offense.PoliceShooting: return "fatal police shooting (PC 192)";
                case Offense.Corruption: return "corruption of an elected official (PC 68)";
                case Offense.Fraud: return "fraud (PC 487)";
                default: return "evading police (VC 2800.2)";
            }
        }

        // What LAPD arrests look like on an ordinary day (rough shares of adult arrests).
        public static Offense StreetArrest(double u)
        {
            if (u < .18) return Offense.DrugPossession;
            if (u < .32) return Offense.Assault;
            if (u < .44) return Offense.Dui;
            if (u < .56) return Offense.PettyTheft;
            if (u < .64) return Offense.Vandalism;
            if (u < .72) return Offense.CarTheft;
            if (u < .80) return Offense.Burglary;
            if (u < .87) return Offense.AssaultDeadlyWeapon;
            if (u < .93) return Offense.Robbery;
            if (u < .97) return Offense.DrugSales;
            if (u < .99) return Offense.Fraud;
            return Offense.Homicide;
        }

        // Felony bail schedule (LA County, rounded); misdemeanors are cited and released.
        public static int Bail(Offense o)
        {
            switch (o)
            {
                case Offense.Homicide: return 2000000;
                case Offense.PoliceShooting: return 1000000;
                case Offense.Corruption: return 250000;
                case Offense.Robbery: return 100000;
                case Offense.Burglary: case Offense.Fraud: return 50000;
                case Offense.CarTheft: return 35000;
                case Offense.AssaultDeadlyWeapon: return 30000;
                case Offense.DrugSales: case Offense.Evading: return 25000;
                case Offense.Vandalism: return 20000;
                default: return 0;
            }
        }

        // Most felony defendants cannot post bail (an agent charges 10 %).
        public static bool StaysInCustody(Offense o, double u)
        {
            if (!Felony(o)) return false;
            if (o == Offense.Homicide) return true;
            if (o == Offense.PoliceShooting || o == Offense.Corruption) return u < .2;
            return u < .6;
        }

        // ------------------------------------------------------------------ the procedure
        public static void Open(Case c, long now, double u)
        {
            c.Stage = Stage.Arrested;
            c.Outcome = Outcome.Pending;
            c.Arrested = now;
            c.DecidedAt = 0;
            c.Custody = StaysInCustody(c.Off, u);
            // PC 825: arraignment within 48 h; a cited misdemeanor gets a court date about three weeks out.
            c.Next = c.Custody || Felony(c.Off) ? AfterCourtDays(now, 1, 8 * 60 + 30) : AfterCourtDays(now, 15, 8 * 60 + 30);
        }

        public static int Sentence(Offense o, double u)
        {
            u = Clamp01(u) * .999;
            switch (o)
            {
                case Offense.Homicide: return 365 * (15 + (int)(u * 11));         // 15 years to life
                case Offense.PoliceShooting: return 365 * (2 + (int)(u * 3));     // manslaughter 2-4 years
                case Offense.Robbery: return 365 * (2 + (int)(u * 4));
                case Offense.AssaultDeadlyWeapon: return 365 * (2 + (int)(u * 3));
                case Offense.Burglary: return 365 * (1 + (int)(u * 3));
                case Offense.DrugSales: return 365 * (3 + (int)(u * 3));
                case Offense.Corruption: return 365 * (2 + (int)(u * 3));
                case Offense.CarTheft: case Offense.Fraud: case Offense.Evading: return 480 + (int)(u * 600);   // 16 months-3 years
                case Offense.Vandalism: return (int)(u * 365);
                case Offense.Assault: return (int)(u * 180);
                case Offense.Dui: return 2 + (int)(u * 3);                         // first DUI: 48 h + probation
                default: return (int)(u * 90);
            }
        }

        // One hearing passes. u1..u3 are random draws. Returns a short English line for the news ticker.
        public static string Advance(Case c, long now, double pace, double u1, double u2, double u3)
        {
            bool felony = Felony(c.Off);
            switch (c.Stage)
            {
                case Stage.Arrested:
                    if (!felony && u1 < .7) return Settle(c, now, Outcome.Plea, u2, "pleads guilty at the arraignment");
                    if (felony) { c.Stage = Stage.Prelim; c.Next = AfterCourtDays(now, 10, 9 * 60); return "arraigned, preliminary hearing in 10 court days"; }
                    c.Stage = Stage.Trial; c.TrialDays = 1 + (int)(Clamp01(u3) * 1.99); c.DayOfTrial = 0; c.Next = AfterDays(now, 30, pace);
                    return "pleads not guilty, trial set";
                case Stage.Prelim:
                    if (c.Evidence < 30 && u1 < .5) { Decide(c, now, Outcome.Dismissed); return "charges dropped for lack of evidence at the preliminary hearing"; }
                    if (u1 < (c.High ? .2 : .75)) return Settle(c, now, Outcome.Plea, u2, "accepts a plea deal");
                    c.Stage = Stage.Trial; c.TrialDays = c.High ? 8 + (int)(Clamp01(u3) * 7.99) : 3 + (int)(Clamp01(u3) * 5.99); c.DayOfTrial = 0; c.Next = AfterDays(now, 60, pace);
                    return "bound over for a jury trial";
                case Stage.Trial:
                    if (c.DayOfTrial < c.TrialDays - 1) { c.DayOfTrial++; c.Next = AfterCourtDays(now, 1, 9 * 60); return "trial, day " + (c.DayOfTrial + 1) + " of " + c.TrialDays; }
                    if (u1 < .05) { c.Outcome = Outcome.Hung; c.DayOfTrial = 0; c.Next = AfterDays(now, 30, pace); return "hung jury: mistrial, new trial set"; }
                    if (u2 < GuiltyChance(c.Evidence)) return Settle(c, now, Outcome.Guilty, u3, "found GUILTY by the jury");
                    Decide(c, now, Outcome.Acquitted);
                    return "ACQUITTED by the jury";
                case Stage.Sentencing:
                    c.SentenceDays = Sentence(c.Off, u1);
                    bool prison = felony && c.SentenceDays > 365;
                    c.Stage = prison ? Stage.Prison : Stage.Closed;
                    c.Custody = prison;
                    c.Release = now + c.SentenceDays * Day;
                    c.Next = prison ? c.Release : now;
                    return "sentenced to " + Years(c.SentenceDays) + (prison ? " in state prison (Bolingbroke)" : felony ? " in county jail and probation" : " and probation");
                case Stage.Prison:
                    if (now < c.Release) { c.Next = c.Release; return ""; }
                    c.Stage = Stage.Closed; c.Custody = false;
                    return "released from Bolingbroke";
                default:
                    return "";
            }
        }

        private static void Decide(Case c, long now, Outcome o)
        {
            c.Outcome = o;
            c.Stage = Stage.Closed;
            c.Custody = false;
            c.DecidedAt = now;
            c.Next = now;
        }

        private static string Settle(Case c, long now, Outcome o, double u, string what)
        {
            c.Outcome = o;
            c.DecidedAt = now;
            c.Stage = Stage.Sentencing;
            c.Next = c.Player || !Felony(c.Off) ? now : AfterCourtDays(now, 14 + (int)(Clamp01(u) * 6), 9 * 60);   // PC 1191: ~20 days
            return what;
        }

        // Jurors convict on strong cases; acquittals happen on weak ones.
        public static double GuiltyChance(int evidence) { return Clamp01(.15 + evidence / 100.0 * .8); }

        public static string Years(int days)
        {
            if (days < 31) return days + " day" + (days > 1 ? "s" : "");
            if (days < 365) return (days / 30) + (days < 60 ? " month" : " months");
            int y = days / 365, m = (days % 365) / 30;
            return y + " year" + (y > 1 ? "s" : "") + (m > 0 ? " and " + m + (m > 1 ? " months" : " month") : "");
        }

        // In-custody defendants with a hearing that day ride the morning bus from Bolingbroke.
        public static bool RidesBus(Case c, long dayStart)
        {
            return c.Custody && !c.Player && c.Next >= dayStart + 8 * 60 && c.Next < dayStart + Day && c.Stage != Stage.Prison && c.Stage != Stage.Closed;
        }

        // 1 = morning run to the courthouse, 2 = afternoon run back to Bolingbroke (weekdays), 0 = none.
        public static int BusWindow(long minute)
        {
            DateTime t = ToDate(minute);
            if (!CourtDay(t.DayOfWeek)) return 0;
            int m = t.Hour * 60 + t.Minute;
            if (m >= 6 * 60 && m < 8 * 60 + 15) return 1;
            if (m >= 16 * 60 + 15 && m < 18 * 60 + 30) return 2;
            return 0;
        }

        // ------------------------------------------------------------------ the player
        // Escaping the police does not wipe the slate: a warrant, then recognition by a patrol.
        public static int WarrantDays(int stars) { return stars <= 1 ? 3 : stars == 2 ? 7 : stars == 3 ? 30 : 0; }   // 0 = until arrested

        public static bool WarrantActive(Case c, long now)
        {
            if (c.Stage != Stage.Warrant) return false;
            int days = WarrantDays(c.Stars);
            return days == 0 || now < c.Arrested + days * Day;
        }

        // Per second a patrol officer keeps you in view: grows with severity, fades with time and a change of clothes.
        public static double RecognizePerSecond(int stars, double daysSince, bool sameOutfit, float distance)
        {
            if (distance > 30f) return 0;
            double p = .02 + .015 * Clamp(stars, 1, 5);
            p *= Math.Exp(-Math.Max(0, daysSince) / 10.0);
            if (!sameOutfit) p *= .25;
            if (distance > 15f) p *= .5;
            return Clamp01(p);
        }

        public static Offense OffenseForStars(int stars) { return stars >= 4 ? Offense.Homicide : stars == 3 ? Offense.AssaultDeadlyWeapon : stars == 2 ? Offense.Evading : Offense.Vandalism; }

        // Your own sentence stays playable: a fine, probation, or a short stay in county jail.
        public static int PlayerFine(Offense o) { return Felony(o) ? 10000 : 1000; }
        public static int PlayerJailHours(Case c) { return c.Outcome == Outcome.Guilty || c.Outcome == Outcome.Plea ? (Felony(c.Off) ? 48 : 0) : 0; }

        // ------------------------------------------------------------------ big cases and the street
        private static readonly string[] First = { "Marcus", "Luis", "Daniel", "Kevin", "Andre", "Jose", "Tyrell", "Arman", "Hyun", "David", "Carlos", "Darnell", "Michael", "Vartan", "Ricardo", "Jamal", "Brandon", "Erik", "Tuan", "Samuel", "Maria", "Keisha", "Lucia", "Ani", "Jennifer", "Tamara" };
        private static readonly string[] Last = { "Johnson", "Hernandez", "Kim", "Washington", "Garcia", "Petrosyan", "Nguyen", "Brooks", "Lopez", "Williams", "Martinez", "Harris", "Sargsyan", "Park", "Robinson", "Ramirez", "Jackson", "Torres", "Lee", "Moore" };

        public static string Name(double u1, double u2) { return First[(int)(Clamp01(u1) * .9999 * First.Length)] + " " + Last[(int)(Clamp01(u2) * .9999 * Last.Length)]; }

        // A high-profile case and how the city feels about it.
        public static void MakeHigh(Case c, double u, double u2)
        {
            c.High = true;
            c.Evidence = 35 + (int)(Clamp01(u2) * 55);
            if (u < .3) { c.Off = Offense.PoliceShooting; c.Feel = Feel.Both; }          // victim's family vs police union
            else if (u < .5) { c.Off = Offense.UnlawfulAssembly; c.Feel = Feel.Support; } // arrested activist
            else if (u < .65) { c.Off = Offense.Corruption; c.Feel = Feel.Anger; }        // city councilmember
            else if (u < .85) { c.Off = Offense.Homicide; c.Feel = Feel.Both; }          // murder trial: victim's family vs supporters
            else { c.Off = Offense.Dui; c.Feel = Feel.Both; }                            // Vinewood star: fans vs critics
        }

        public static string Who(Case c)
        {
            if (!c.High) return c.Name;
            switch (c.Off)
            {
                case Offense.PoliceShooting: return "officer " + c.Name + " (LSPD)";
                case Offense.UnlawfulAssembly: return "activist " + c.Name;
                case Offense.Corruption: return "councilmember " + c.Name;
                case Offense.Dui: return "Vinewood star " + c.Name;
                default: return c.Name;
            }
        }

        public static bool JustDecided(Case c, long now) { return c.DecidedAt > 0 && now >= c.DecidedAt && now - c.DecidedAt < 6 * 60; }

        // How many people come to the steps (before the cap): hearing days small, trial days bigger, verdict day full.
        public static int CrowdSize(Case c, long now, int cap)
        {
            if (!c.High || c.Feel == Feel.None || cap <= 0) return 0;
            DateTime t = ToDate(now);
            if (t.Hour < 7 || t.Hour >= 21) return 0;
            bool hearingToday = SameDay(c.Next, now) && CourtDay(t.DayOfWeek);
            bool verdictDay = c.Stage == Stage.Trial && c.DayOfTrial >= c.TrialDays - 1 && hearingToday;
            double size = 0;
            if (hearingToday) size = c.Stage == Stage.Trial ? .5 : .3;
            if (verdictDay || JustDecided(c, now)) size = 1;
            return (int)Math.Round(size * cap);
        }

        // The mood of the street: a silent vigil for a victim (white march), a rally, a march; joy or anger after a verdict.
        public static Mood MoodOf(Case c, bool decided)
        {
            if (!decided) return c.Feel == Feel.Support ? Mood.Rally : c.Off == Offense.Homicide || c.Off == Offense.PoliceShooting ? Mood.Vigil : Mood.March;
            bool convicted = c.Outcome == Outcome.Guilty || c.Outcome == Outcome.Plea;
            switch (c.Off)
            {
                case Offense.PoliceShooting: return convicted ? Mood.Celebration : Mood.Tense;   // the officer walks free: anger
                case Offense.UnlawfulAssembly: return convicted ? Mood.Tense : Mood.Celebration;
                case Offense.Corruption: return convicted ? Mood.Celebration : Mood.Tense;
                default: return convicted ? Mood.Rally : Mood.Tense;
            }
        }

        public static string[] Slogans(Case c, Mood m)
        {
            string n = c.Name.Split(' ')[0];
            switch (m)
            {
                case Mood.Vigil: return new[] { "Silent vigil: silence, candles, portraits of the victim.", "\"Justice and truth.\"" };
                case Mood.Celebration: return new[] { "\"Justice has been served!\"", "Applause and hugs on the steps." };
                case Mood.Tense: return new[] { "\"No justice, no peace!\"", "\"Never forget, never forgive!\"", "Flares and whistles, the crowd pushes toward the steps." };
                default:
                    if (c.Off == Offense.UnlawfulAssembly) return new[] { "\"Free " + n + "!\"", "\"We will not back down!\"", "\"The streets are ours!\"" };
                    if (c.Off == Offense.PoliceShooting) return new[] { "\"Justice for the victim!\"", "Across the way, the police union: \"Support our officers\"." };
                    if (c.Off == Offense.Corruption) return new[] { "\"Resign!\"", "\"Give the money back!\"" };
                    return new[] { "\"Justice!\"", "Signs and a megaphone in front of the steps." };
            }
        }

        // PC 409: three dispersal orders before the line moves. Anger builds while nothing happens.
        public const int Orders = 3;
        public static bool Escalates(double ratePerMinute, double minutes, double u) { return u < 1 - Math.Exp(-Math.Max(0, ratePerMinute) * Math.Max(0, minutes)); }

        // ------------------------------------------------------------------ save
        // C|id|name|off|stage|feel|outcome|player|custody|high|arrested|next|release|evidence|trialDays|dayOfTrial|sentence|stars|decided|outfit
        public static string Serialize(List<Case> cases)
        {
            StringBuilder b = new StringBuilder("# Justice LS - cases (do not edit by hand)\n");
            foreach (Case c in cases)
                b.Append("C|").Append(c.Id).Append('|').Append(Clean(c.Name)).Append('|').Append((int)c.Off).Append('|').Append((int)c.Stage).Append('|').Append((int)c.Feel)
                 .Append('|').Append((int)c.Outcome).Append('|').Append(c.Player ? 1 : 0).Append('|').Append(c.Custody ? 1 : 0).Append('|').Append(c.High ? 1 : 0)
                 .Append('|').Append(c.Arrested.ToString(Inv)).Append('|').Append(c.Next.ToString(Inv)).Append('|').Append(c.Release.ToString(Inv))
                 .Append('|').Append(c.Evidence).Append('|').Append(c.TrialDays).Append('|').Append(c.DayOfTrial).Append('|').Append(c.SentenceDays)
                 .Append('|').Append(c.Stars).Append('|').Append(c.DecidedAt.ToString(Inv)).Append('|').Append(Clean(c.Outfit)).Append('\n');
            return b.ToString();
        }

        public static List<Case> Parse(string text)
        {
            List<Case> list = new List<Case>();
            if (text == null) return list;
            foreach (string raw in text.Split('\n'))
            {
                string[] f = raw.TrimEnd('\r').Split('|');
                if (f[0] != "C" || f.Length < 20) continue;
                try
                {
                    list.Add(new Case
                    {
                        Id = I(f[1]), Name = f[2], Off = (Offense)Clamp(I(f[3]), 0, 15), Stage = (Stage)Clamp(I(f[4]), 0, 7), Feel = (Feel)Clamp(I(f[5]), 0, 3),
                        Outcome = (Outcome)Clamp(I(f[6]), 0, 5), Player = f[7] == "1", Custody = f[8] == "1", High = f[9] == "1",
                        Arrested = L(f[10]), Next = L(f[11]), Release = L(f[12]), Evidence = I(f[13]), TrialDays = I(f[14]), DayOfTrial = I(f[15]),
                        SentenceDays = I(f[16]), Stars = I(f[17]), DecidedAt = L(f[18]), Outfit = f[19]
                    });
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return list;
        }

        private static string Clean(string s) { return string.IsNullOrEmpty(s) ? "" : s.Replace("|", "/").Replace("\n", " ").Replace("\r", ""); }
        private static int I(string s) { return int.Parse(s, NumberStyles.Integer, Inv); }
        private static long L(string s) { return long.Parse(s, NumberStyles.Integer, Inv); }

        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
        public static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    }
}
