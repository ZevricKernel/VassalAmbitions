using System;
using System.Globalization;

namespace VassalAmbitions
{
    /// <summary>Saved ambition state for one vassal clan.</summary>
    internal sealed class ClanAmbitionRecord
    {
        public string ClanId;
        public string LeaderId;     // used to detect a change of leader (death, succession)
        public string KingdomId;    // used to detect a change of kingdom
        public AmbitionType Ambition;
        public AmbitionStage Stage;
        public float Discontent;    // 0-100
        public int AssignedDay;     // campaign day the current ambition was assigned
        public int LastReviewDay;

        // Phase 2: values seen at the last review, used to notice changes (-1 = unknown)
        public int LastFiefCount = -1;
        public int LastWarCount = -1;

        // Phase 3: petitions and promises
        public int LastPetitionDay;     // 0 = never
        public int PromiseDeadlineDay;  // 0 = no promise outstanding
        public int PromiseBaseline;     // fief count when the promise was made

        // Phase 6: conversation
        public int LastBribeDay;        // 0 = never
        public bool PlayerBacked;       // the player told this leader they would stand with them

        // Not saved: recomputed at every review
        public float Bond;

        // Testing aid: a frozen record keeps the ambition and discontent that were set by console command
        public bool Frozen;

        public string ToLine()
        {
            return string.Join("|", new string[]
            {
                ClanId ?? "",
                LeaderId ?? "",
                KingdomId ?? "",
                I((int)Ambition),
                I((int)Stage),
                Discontent.ToString("R", CultureInfo.InvariantCulture),
                I(AssignedDay),
                I(LastReviewDay),
                I(LastFiefCount),
                I(LastWarCount),
                I(LastPetitionDay),
                I(PromiseDeadlineDay),
                I(PromiseBaseline),
                Frozen ? "1" : "0",
                I(LastBribeDay),
                PlayerBacked ? "1" : "0"
            });
        }

        private static string I(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryInt(string s, out int v)
        {
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>Reads a saved line. Accepts the 8-field format of the first version, the 14-field one and the current 16-field one.</summary>
        public static ClanAmbitionRecord FromLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            string[] p = line.Split('|');
            if ((p.Length != 8 && p.Length != 14 && p.Length != 16) || p[0].Length == 0) return null;

            int ambition, stage, assigned, reviewed;
            float discontent;
            if (!TryInt(p[3], out ambition)) return null;
            if (!TryInt(p[4], out stage)) return null;
            if (!float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out discontent)) return null;
            if (!TryInt(p[6], out assigned)) return null;
            if (!TryInt(p[7], out reviewed)) return null;
            if (!Enum.IsDefined(typeof(AmbitionType), ambition)) return null;
            if (!Enum.IsDefined(typeof(AmbitionStage), stage)) return null;

            var r = new ClanAmbitionRecord
            {
                ClanId = p[0],
                LeaderId = p[1],
                KingdomId = p[2],
                Ambition = (AmbitionType)ambition,
                Stage = (AmbitionStage)stage,
                Discontent = discontent,
                AssignedDay = assigned,
                LastReviewDay = reviewed
            };

            if (p.Length >= 14)
            {
                int fiefs, wars, petition, deadline, baseline;
                if (!TryInt(p[8], out fiefs) || !TryInt(p[9], out wars) || !TryInt(p[10], out petition)
                    || !TryInt(p[11], out deadline) || !TryInt(p[12], out baseline)) return null;
                r.LastFiefCount = fiefs;
                r.LastWarCount = wars;
                r.LastPetitionDay = petition;
                r.PromiseDeadlineDay = deadline;
                r.PromiseBaseline = baseline;
                r.Frozen = p[13] == "1";
                if (p.Length == 16)
                {
                    int bribe;
                    if (!TryInt(p[14], out bribe)) return null;
                    r.LastBribeDay = bribe;
                    r.PlayerBacked = p[15] == "1";
                }
            }
            return r;
        }
    }
}
