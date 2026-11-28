using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace JusticeLS
{
    // Prisoner transport between Bolingbroke and the courthouse, on weekdays: the morning run brings the
    // in-custody defendants who have a hearing that day, the afternoon run takes them back. A bus (pbus) when
    // there are several, a transport van (policet) for one or two, a sheriff escort for a high-profile prisoner.
    // The run you see is real: it drives the whole way on the road network. Built only when you are near either
    // end (or with the demo key), deleted 650 m behind you.
    public sealed partial class JusticeScript
    {
        private sealed class Run
        {
            public Vehicle Bus, Escort;
            public Ped Driver;
            public readonly List<Ped> Inside = new List<Ped>();
            public readonly List<Entity> Ents = new List<Entity>();
            public Vector3 To;
            public bool ToCourt, Unloaded;
            public int UnloadedAt;
        }

        private readonly List<Run> runs = new List<Run>();
        private long doneMorning = -1, doneEvening = -1;
        private readonly OutputArgument outP = new OutputArgument(), outH = new OutputArgument();

        private void BusTick(Ped me, int now, long minute)
        {
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                Run r = runs[i];
                if (r.Bus == null || !r.Bus.Exists() || r.Bus.IsDead || Flat(me.Position, r.Bus.Position) > 650f || (r.Unloaded && now - r.UnloadedAt > 30000))
                {
                    Drop(r.Ents);
                    runs.RemoveAt(i);
                    continue;
                }
                if (!r.Unloaded && r.ToCourt && Flat(r.Bus.Position, r.To) < 25f && r.Bus.Speed < 1f) Unload(r, now);
            }

            int w = Rules.BusWindow(minute);
            if (w == 0 || runs.Count >= 2) return;
            long day = minute / Rules.Day;
            if ((w == 1 && doneMorning == day) || (w == 2 && doneEvening == day)) return;
            bool nearCourt = Flat(me.Position, court) < 400f, nearPrison = Flat(me.Position, prison) < 400f;
            if (!nearCourt && !nearPrison) return;
            if (w == 1) doneMorning = day; else doneEvening = day;

            long dayStart = day * Rules.Day;
            int riders = 0;
            bool high = false;
            foreach (Case c in cases)
                if (w == 1 ? Rules.RidesBus(c, dayStart) : (c.Custody && !c.Player && c.Stage != Stage.Prison && c.Stage != Stage.Closed && rng.NextDouble() < .15))
                { riders++; high |= c.High; }
            if (riders == 0) return;

            bool toCourt = w == 1;
            Vector3 dest = toCourt ? SallyPort() : prison;
            Vector3 origin = toCourt ? prison : SallyPort();
            // Seen from the destination: it arrives from down the road. Seen from the origin: it leaves.
            bool atDest = toCourt ? nearCourt : nearPrison;
            Vector3 start = atDest ? dest + Toward(dest, origin) * 280f : origin;
            StartRun(start, dest, toCourt, Math.Min(riders, 8), high);
        }

        private Vector3 SallyPort()
        {
            if (Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, court.X, court.Y, court.Z, outP, outH, 1, 3f, 0)) return outP.GetResult<Vector3>();
            return court;
        }

        private static Vector3 Toward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; d.Z = 0f;
            d.Normalize();
            return d;
        }

        private bool StartRun(Vector3 near, Vector3 dest, bool toCourt, int riders, bool high)
        {
            if (!Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, near.X, near.Y, near.Z, outP, outH, 1, 3f, 0)) return false;
            Vector3 at = outP.GetResult<Vector3>();
            float heading = HeadingOf(Toward(at, dest));
            Run r = new Run { To = dest, ToCourt = toCourt };
            r.Bus = SpawnCar(riders >= 3 ? "pbus" : "policet", at, heading);
            if (r.Bus == null) return false;
            r.Ents.Add(r.Bus);
            r.Driver = SpawnPed("s_m_m_prisguard_01", at + new Vector3(0f, 0f, 3f), heading);
            if (r.Driver == null) { Drop(r.Ents); return false; }
            r.Ents.Add(r.Driver);
            r.Driver.SetIntoVehicle(r.Bus, VehicleSeat.Driver);
            r.Driver.BlockPermanentEvents = true;
            int seats = Function.Call<int>(Hash.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS, r.Bus);
            for (int i = 0; i < Math.Min(riders, Math.Min(seats, 6)); i++)
            {
                Ped p = SpawnPed(i % 3 == 2 ? "s_m_y_prismuscl_01" : "s_m_y_prisoner_01", at + new Vector3(0f, 0f, 4f + i), heading);
                if (p == null) continue;
                Function.Call(Hash.SET_PED_INTO_VEHICLE, p, r.Bus, i);
                p.BlockPermanentEvents = true;
                r.Inside.Add(p); r.Ents.Add(p);
            }
            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, r.Driver, r.Bus, dest.X, dest.Y, dest.Z, 20f, 786603, 15f);
            if (high)
            {
                // High-profile prisoner: a sheriff unit follows the bus.
                Vector3 behind = at - Dir(heading) * 14f;
                r.Escort = SpawnCar("sheriff", behind, heading);
                Ped dep = r.Escort != null ? SpawnPed("s_m_y_sheriff_01", behind + new Vector3(0f, 0f, 3f), heading) : null;
                if (r.Escort != null) r.Ents.Add(r.Escort);
                if (dep != null)
                {
                    r.Ents.Add(dep);
                    dep.SetIntoVehicle(r.Escort, VehicleSeat.Driver);
                    dep.BlockPermanentEvents = true;
                    Function.Call(Hash.TASK_VEHICLE_ESCORT, dep, r.Escort, r.Bus, -1, 25f, 786603, 10f, 0, 20f);
                }
            }
            runs.Add(r);
            Log("BUS " + (toCourt ? "-> courthouse" : "-> Bolingbroke") + " riders=" + r.Inside.Count + (high ? " escorted" : ""));
            return true;
        }

        // At the courthouse: deputies walk the prisoners inside through the side door.
        private void Unload(Run r, int now)
        {
            r.Unloaded = true;
            r.UnloadedAt = now;
            Vector3 door = court + front * .5f;
            foreach (Ped p in r.Inside)
            {
                if (!p.Exists()) continue;
                p.Task.LeaveVehicle(r.Bus, LeaveVehicleFlags.None);
                p.Task.FollowNavMeshTo(door, PedMoveBlendRatio.Walk, 25000, 1f, (FollowNavMeshFlags)0, 0f);
            }
            if (r.Driver != null && r.Driver.Exists())
            {
                r.Driver.Task.LeaveVehicle(r.Bus, LeaveVehicleFlags.None);
                r.Driver.Task.FollowNavMeshTo(door, PedMoveBlendRatio.Walk, 25000, 1.5f, (FollowNavMeshFlags)0, 0f);
            }
            Log("BUS unloaded at the courthouse");
        }

        private void ClearBuses()
        {
            foreach (Run r in runs) Drop(r.Ents);
            runs.Clear();
        }

        private void DemoBus(Ped me, long minute)
        {
            if (runs.Count >= 2) return;
            bool toCourt = Flat(me.Position, court) < Flat(me.Position, prison);
            Vector3 dest = toCourt ? SallyPort() : prison;
            bool ok = StartRun(me.Position - me.ForwardVector * 60f, dest, toCourt, 4, true);
            GTA.UI.Notification.PostTicker(ok ? "~b~Demo~s~: prison transport heading to " + (toCourt ? "the courthouse" : "Bolingbroke") + "." : "~b~Demo~s~: no road here.", false, false);
        }
    }
}
