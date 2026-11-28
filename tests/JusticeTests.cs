using System;
using System.Collections.Generic;
using JusticeLS;

// Console tests of the pure rules (no game needed). Exit code 1 if any check fails.
public static class JusticeTests
{
    private static int pass, fail;

    private static void Check(bool ok, string what)
    {
        if (ok) pass++; else { fail++; Console.WriteLine("FAIL " + what); }
    }

    public static int Main()
    {
        Calendar(); Offenses(); Procedure(); Player(); Street(); Save();
        Console.WriteLine("TESTS " + pass + " ok, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }

    private static long M(int y, int mo, int d, int h, int mi) { return Rules.GameMinute(y, mo, d, h, mi); }

    private static void Calendar()
    {
        long fri = M(2026, 11, 20, 15, 0);   // Friday
        Check(Rules.ToDate(fri).DayOfWeek == DayOfWeek.Friday, "20/11/2026 is a Friday");
        Check(Rules.ToDate(Rules.AfterCourtDays(fri, 1, 510)).DayOfWeek == DayOfWeek.Monday, "next court day after a Friday = Monday");
        Check(Rules.ToDate(Rules.AfterCourtDays(fri, 10, 540)).DayOfWeek == DayOfWeek.Friday && Rules.AfterCourtDays(fri, 10, 540) - fri > 13 * Rules.Day, "10 court days = 2 weeks");
        Check(Rules.ToDate(Rules.AfterCourtDays(fri, 1, 510)).Hour == 8 && Rules.ToDate(Rules.AfterCourtDays(fri, 1, 510)).Minute == 30, "hearing at 8:30");
        Check(Rules.InSession(M(2026, 11, 20, 10, 0)) && !Rules.InSession(M(2026, 11, 20, 17, 0)) && !Rules.InSession(M(2026, 11, 21, 10, 0)), "hearings on weekdays 8:30-16:30");
        long a = Rules.AfterDays(fri, 60, 1.0);
        Check(a - fri >= 59 * Rules.Day && Rules.CourtDay(Rules.ToDate(a).DayOfWeek), "60 days then a court day");
        Check(Rules.AfterDays(fri, 60, .25) < a, "faster pace");
        Check(Rules.SameDay(M(2026, 11, 20, 1, 0), M(2026, 11, 20, 23, 0)) && !Rules.SameDay(M(2026, 11, 20, 23, 0), M(2026, 11, 21, 1, 0)), "same day");
    }

    private static void Offenses()
    {
        Check(Rules.Felony(Offense.Robbery) && !Rules.Felony(Offense.Dui) && !Rules.Felony(Offense.UnlawfulAssembly), "misdemeanors and felonies");
        Check(Rules.Bail(Offense.Homicide) > Rules.Bail(Offense.Robbery) && Rules.Bail(Offense.PettyTheft) == 0, "cautions");
        Check(Rules.StaysInCustody(Offense.Homicide, .99) && !Rules.StaysInCustody(Offense.Dui, 0), "detention");
        int drugs = 0;
        Random r = new Random(2);
        for (int i = 0; i < 10000; i++) if (Rules.StreetArrest(r.NextDouble()) == Offense.DrugPossession) drugs++;
        Check(drugs > 1600 && drugs < 2000, "18 % of arrests: drugs");
        foreach (Offense o in Enum.GetValues(typeof(Offense))) Check(Rules.Label(o).Length > 5, "label " + o);
        Check(Rules.Sentence(Offense.Homicide, 0) == 15 * 365 && Rules.Sentence(Offense.Dui, 0) == 2, "peines");
        Check(Rules.Years(10) == "10 days" && Rules.Years(90) == "3 months" && Rules.Years(365 * 2 + 60) == "2 years and 2 months", "plain-language durations");
    }

    private static void Procedure()
    {
        long now = M(2026, 11, 16, 14, 0);   // Monday
        Case c = new Case { Off = Offense.Robbery, Evidence = 80 };
        Rules.Open(c, now, .1);
        Check(c.Stage == Stage.Arrested && c.Custody && c.Next - now < 2 * Rules.Day, "arraignment within 48 h");
        string s = Rules.Advance(c, c.Next, 1, .9, .5, .5);
        Check(c.Stage == Stage.Prelim && s.Length > 0, "felony: preliminary hearing");
        Rules.Advance(c, c.Next, 1, .1, .5, .5);
        Check(c.Stage == Stage.Sentencing && c.Outcome == Outcome.Plea && c.DecidedAt > 0, "plaider-coupable");
        Check(c.Next - c.DecidedAt >= 14 * Rules.Day, "sentencing about 20 days later");
        Rules.Advance(c, c.Next, 1, .5, .5, .5);
        Check(c.Stage == Stage.Prison && c.Custody && c.Release > c.Next - 1, "state prison");
        Rules.Advance(c, c.Release + 1, 1, .5, .5, .5);
        Check(c.Stage == Stage.Closed && !c.Custody, "liberation");

        Case t = new Case { Off = Offense.Homicide, Evidence = 10, High = true };
        Rules.Open(t, now, .5);
        Rules.Advance(t, t.Next, 1, .9, .5, .0);
        Rules.Advance(t, t.Next, 1, .9, .5, .0);
        Check(t.Stage == Stage.Trial && t.TrialDays >= 8, "big trial: 8 days or more");
        for (int i = 0; i < t.TrialDays - 1; i++) Rules.Advance(t, t.Next, 1, .9, .99, .5);
        Check(t.Stage == Stage.Trial && t.DayOfTrial == t.TrialDays - 1, "last day of trial");
        Rules.Advance(t, t.Next, 1, .9, .99, .5);
        Check(t.Stage == Stage.Closed && t.Outcome == Outcome.Acquitted && t.DecidedAt > 0, "acquittement");

        Case h = new Case { Off = Offense.Burglary, Stage = Stage.Trial, TrialDays = 1 };
        Rules.Advance(h, now, 1, .01, .5, .5);
        Check(h.Outcome == Outcome.Hung && h.Stage == Stage.Trial && h.Next > now, "hung jury = new trial");

        Case d = new Case { Off = Offense.Burglary, Stage = Stage.Prelim, Evidence = 10 };
        Rules.Advance(d, now, 1, .1, .5, .5);
        Check(d.Outcome == Outcome.Dismissed && d.Stage == Stage.Closed, "dismissed for lack of evidence");

        Case m = new Case { Off = Offense.Dui };
        Rules.Open(m, now, .5);
        Check(!m.Custody && m.Next - now > 14 * Rules.Day, "misdemeanor: summons three weeks out");
        Rules.Advance(m, m.Next, 1, .1, .5, .5);
        Check(m.Stage == Stage.Sentencing && m.Next == m.DecidedAt, "guilty plea, immediate sentence");
        Check(Rules.GuiltyChance(100) > Rules.GuiltyChance(20) && Rules.GuiltyChance(-5) >= 0, "evidence and verdict");

        long day = now - now % Rules.Day;
        Case bus = new Case { Custody = true, Stage = Stage.Prelim, Next = day + 9 * 60 };
        Check(Rules.RidesBus(bus, day) && !Rules.RidesBus(bus, day + Rules.Day), "in-custody defendant on the morning bus");
        Check(Rules.BusWindow(M(2026, 11, 16, 7, 0)) == 1 && Rules.BusWindow(M(2026, 11, 16, 17, 0)) == 2 && Rules.BusWindow(M(2026, 11, 16, 12, 0)) == 0 && Rules.BusWindow(M(2026, 11, 15, 7, 0)) == 0, "morning and evening runs on weekdays");
    }

    private static void Player()
    {
        Case w = new Case { Stage = Stage.Warrant, Stars = 2, Arrested = 0 };
        Check(Rules.WarrantActive(w, 6 * Rules.Day) && !Rules.WarrantActive(w, 8 * Rules.Day), "2-star warrant: 7 days");
        w.Stars = 4;
        Check(Rules.WarrantActive(w, 400 * Rules.Day), "4-star warrant: until arrested");
        Check(Rules.RecognizePerSecond(3, 0, true, 10f) > Rules.RecognizePerSecond(3, 0, false, 10f), "changing clothes helps");
        Check(Rules.RecognizePerSecond(3, 0, true, 10f) > Rules.RecognizePerSecond(3, 20, true, 10f), "time erases memories");
        Check(Rules.RecognizePerSecond(3, 0, true, 40f) == 0, "too far");
        Check(Rules.OffenseForStars(5) == Offense.Homicide && Rules.OffenseForStars(1) == Offense.Vandalism, "stars -> offense");
        Check(Rules.PlayerFine(Offense.Robbery) > Rules.PlayerFine(Offense.Dui), "player fines");
        Check(Rules.PlayerJailHours(new Case { Off = Offense.Robbery, Outcome = Outcome.Guilty }) == 48 && Rules.PlayerJailHours(new Case { Off = Offense.Robbery, Outcome = Outcome.Acquitted }) == 0, "48 h of county jail at most");
    }

    private static void Street()
    {
        Check(Rules.Name(0, 0).Length > 3 && Rules.Name(1, 1).Length > 3, "noms");
        Case c = new Case { Name = "Ani Park" };
        Rules.MakeHigh(c, .1, .5);
        Check(c.High && c.Off == Offense.PoliceShooting && c.Feel == Feel.Both && Rules.Who(c).Contains("LSPD"), "officer on trial");
        long now = Rules.GameMinute(2026, 11, 16, 11, 0);
        c.Stage = Stage.Trial; c.TrialDays = 10; c.DayOfTrial = 3; c.Next = now - 60;
        Check(Rules.CrowdSize(c, now, 16) == 8, "trial day: half crowd");
        c.DayOfTrial = 9;
        Check(Rules.CrowdSize(c, now, 16) == 16, "verdict day: full crowd");
        Check(Rules.CrowdSize(c, Rules.GameMinute(2026, 11, 16, 23, 0), 16) == 0, "nobody at night");
        Check(Rules.CrowdSize(new Case { High = false }, now, 16) == 0, "ordinary case: nobody");
        Check(Rules.MoodOf(c, false) == Mood.Vigil, "before the verdict: vigil");
        c.Outcome = Outcome.Acquitted;
        Check(Rules.MoodOf(c, true) == Mood.Tense, "officer acquitted: anger");
        c.Outcome = Outcome.Guilty;
        Check(Rules.MoodOf(c, true) == Mood.Celebration, "officer convicted: joy");
        Case a = new Case { Name = "Maria Lopez", Off = Offense.UnlawfulAssembly, Feel = Feel.Support, High = true };
        Check(Rules.MoodOf(a, false) == Mood.Rally && Rules.Slogans(a, Mood.Rally)[0].Contains("Maria"), "\"Free Maria!\"");
        Check(Rules.Slogans(a, Mood.Tense).Length >= 2 && Rules.Slogans(a, Mood.Vigil).Length >= 1, "slogans");
        a.DecidedAt = now - 30;
        Check(Rules.JustDecided(a, now) && !Rules.JustDecided(a, now + 7 * 60), "just after the verdict");
        Check(Rules.Escalates(10, 10, .5) && !Rules.Escalates(0, 10, .01), "tension rises");
    }

    private static void Save()
    {
        List<Case> l = new List<Case> { new Case { Id = 4, Name = "Jose Kim", Off = Offense.DrugSales, Stage = Stage.Trial, Feel = Feel.Anger, Outcome = Outcome.Hung, Player = true, Custody = true, High = true, Arrested = 10, Next = 20, Release = 30, Evidence = 55, TrialDays = 6, DayOfTrial = 2, SentenceDays = 400, Stars = 3, DecidedAt = 15, Outfit = "11/4/6" } };
        List<Case> r = Rules.Parse(Rules.Serialize(l));
        Check(r.Count == 1, "case reloaded");
        Case c = r[0];
        Check(c.Id == 4 && c.Name == "Jose Kim" && c.Off == Offense.DrugSales && c.Stage == Stage.Trial && c.Feel == Feel.Anger && c.Outcome == Outcome.Hung, "fields 1");
        Check(c.Player && c.Custody && c.High && c.Arrested == 10 && c.Next == 20 && c.Release == 30 && c.Evidence == 55, "fields 2");
        Check(c.TrialDays == 6 && c.DayOfTrial == 2 && c.SentenceDays == 400 && c.Stars == 3 && c.DecidedAt == 15 && c.Outfit == "11/4/6", "fields 3");
        Check(Rules.Parse("C|x\n#\nC|1|a|b").Count == 0 && Rules.Parse(null).Count == 0, "damaged lines ignored");
    }
}
