using System;

namespace Crosswind.Core
{
    /// <summary>
    /// Moments worth a photograph. The first jet to park at an airport is announced once (<see cref="Moment"/>), so the
    /// player can take its picture; the picture an airport is remembered by carries a note of what it shows
    /// (<c>State.photoNote</c>: the first jet, the final departure), and both go with it into the hall of fame.
    /// </summary>
    public sealed partial class Sim
    {
        public const string MomentFirstJet = "firstjet";

        /// <summary>Jets are the classes from C up; A and B are propeller aircraft.</summary>
        public static bool Jet(AircraftClass c) { return c >= AircraftClass.C; }

        /// <summary>A moment has come: which, and the flight it belongs to.</summary>
        public event Action<string, FlightState> Moment;

        /// <summary>A save from before moments were kept that already flies a jet route has had its first jet.</summary>
        void RepairMoments()
        {
            if (State.momentsKept) return;
            State.momentsKept = true;
            if (State.contracts.Exists(c => Jet(Content.Routes[c.route].Class)) || State.bookings.Exists(b => Jet((AircraftClass)b.plane))) State.firstJet = true;
        }

        /// <summary>A flight has reached its stand.</summary>
        void ParkedMoment(FlightState f)
        {
            if (State.firstJet || !Jet(Content.Routes[f.route].Class)) return;
            State.firstJet = true;
            Moment?.Invoke(MomentFirstJet, f);
        }

        /// <summary>Notes what this airport's photo shows ("": an ordinary picture).</summary>
        public void NotePhoto(string note) { State.photoNote = note ?? ""; }
    }
}
