using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>
    /// The dispatcher. The first turnaround is serviced by hand; from then on a dispatcher keeps a short list of
    /// standing orders. Send a crew that is busy and the order is held: the crew goes the moment it is free. An
    /// order can also be given ahead, for a job an aircraft will want once it is parked (or the tug while it
    /// boards). The list is short (it grows with the tower), so a manager, who needs no orders at all, is still
    /// worth hiring; what the dispatcher buys is time to look away.
    /// </summary>
    public sealed partial class Sim
    {
        /// <summary>Turnarounds handled before the dispatcher comes on duty.</summary>
        public const int DispatcherFlights = 1;
        public bool DispatcherOpen { get { return State.flightsHandled >= DispatcherFlights; } }
        /// <summary>Orders the dispatcher can hold at once.</summary>
        public int DispatcherSlots { get { return 2 + Level("tower") / 2; } }

        static int Bit(Service s) { return 1 << (int)s; }

        /// <summary>Whether the dispatcher holds an order for this service on this flight.</summary>
        public bool Ordered(FlightState f, Service s) { return f != null && (f.orders & Bit(s)) != 0; }

        /// <summary>Orders held now.</summary>
        public int OrdersHeld
        {
            get { int n = 0; foreach (var f in State.flights) for (int o = f.orders; o != 0; o &= o - 1) n++; return n; }
        }

        /// <summary>
        /// The services this flight still wants that nobody has been sent for, in the order they come: at the stand
        /// its ground services, then (once boarded, or ahead of time) the spray in snow and the tug.
        /// </summary>
        public List<Service> Upcoming(FlightState f)
        {
            var list = new List<Service>();
            if (f == null || f.phase >= Phase.TaxiOut) return list;
            var r = Content.Routes[f.route];
            if (f.phase < Phase.Service) { foreach (var n in r.Needs) if (!Content.OnDeparture(n)) list.Add(n); }
            else foreach (var j in f.jobs) if (!j.done && !j.dispatched) list.Add(j.service);
            if (!(f.phase == Phase.Board && f.boarded))
            {
                if (Weather == Weather.Snow && Crews(Service.Deice) > 0) list.Add(Service.Deice);
                if (r.Needs.Contains(Service.Pushback)) list.Add(Service.Pushback);
            }
            return list;
        }

        /// <summary>The next job this flight wants somebody to send a crew for (null: none: each is on its way, on the
        /// dispatcher's list, or a manager's to send).</summary>
        public Service? NextJob(FlightState f)
        {
            foreach (var s in Upcoming(f)) if (!Ordered(f, s) && !Managed(f, s)) return s;
            return null;
        }

        /// <summary>Whether a crew can be sent this moment for this service (it is wanted now, not later).</summary>
        public bool WantedNow(FlightState f, Service s)
        {
            if (f == null) return false;
            if (f.phase == Phase.Service) return f.jobs.Exists(j => j.service == s && !j.dispatched && !j.done);
            if (f.phase != Phase.Board || !f.boarded) return false;
            var next = f.jobs.Find(j => !j.done);
            return next != null && next.service == s && !next.dispatched;
        }

        /// <summary>
        /// Game seconds this flight has left to be away on time, counted from its parking (the whole allowance while
        /// it is still coming in; below zero: it is late).
        /// </summary>
        public float TimeLeft(FlightState f)
        {
            var r = Content.Routes[f.route];
            var contract = State.contracts.Find(c => c.route == f.route);
            float allowed = OnTimeTarget(r) * TermsPatience(contract != null ? contract.terms : 0);
            if (f.phase < Phase.Deplane) return allowed;
            return allowed - (float)(State.time - f.parkedAt - f.held);
        }

        /// <summary>Why the dispatcher can't take this order (null: it can).</summary>
        public string OrderBlocked(int flightId, Service s)
        {
            var f = State.flights.Find(x => x.id == flightId);
            if (f == null) return "That flight has gone";
            if (!DispatcherOpen) return "The dispatcher starts after your first turnaround";
            if (Ordered(f, s)) return "Already on the dispatcher's list";
            if (Managed(f, s)) return "Your " + Content.Facilities[Content.ServiceFacility(s)].Name.ToLower() + " manager sends it";
            if (!Upcoming(f).Contains(s)) return "It doesn't need that";
            if (Crews(s) <= 0) return "Needs " + Content.Facilities[Content.ServiceFacility(s)].Name;
            if (OrdersHeld >= DispatcherSlots) return "The dispatcher's list is full (" + DispatcherSlots + "): a bigger tower holds more";
            return null;
        }

        /// <summary>Gives the dispatcher a standing order: the crew is sent as soon as the job is wanted and a crew is free.</summary>
        public bool Order(int flightId, Service s)
        {
            if (OrderBlocked(flightId, s) != null) return false;
            var f = State.flights.Find(x => x.id == flightId);
            f.orders |= Bit(s);
            State.ordersGiven++;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Takes an order back off the list.</summary>
        public bool CancelOrder(int flightId, Service s)
        {
            var f = State.flights.Find(x => x.id == flightId);
            if (!Ordered(f, s)) return false;
            f.orders &= ~Bit(s);
            Changed?.Invoke();
            return true;
        }

        /// <summary>In the turnaround loop: a job with a standing order goes like a managed one, and the order is done.</summary>
        bool Sends(FlightState f, ServiceJob j)
        {
            bool ordered = Ordered(f, j.service);
            if (!ordered && !Managed(f, j.service)) return false;
            if (!CrewFree(j.service)) return false;
            // The dispatcher's list goes first: a manager leaves the crew for an order that wants it this moment.
            if (!ordered && State.flights.Exists(o => o != f && Ordered(o, j.service) && WantedNow(o, j.service))) return false;
            if (ordered) f.orders &= ~Bit(j.service);
            return true;
        }
    }
}
