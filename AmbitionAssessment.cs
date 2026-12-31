using System;
using System.Collections.Generic;
using System.Globalization;

namespace VassalAmbitions
{
    /// <summary>The result of scoring one clan at one moment: ambition scores and the discontent it is drifting towards.</summary>
    internal sealed class AmbitionAssessment
    {
        public readonly float[] Scores = new float[4];
        public string Facts = "";

        /// <summary>0 to 1: how tied the clan is to the ruler, which overrides its own inclination towards treason.</summary>
        public float LoyaltyBond;
        public string LoyaltyDetail = "";

        /// <summary>Each term that makes up the discontent target, for the explain command.</summary>
        public readonly List<string> DiscontentLines = new List<string>();
        public float DiscontentRaw;

        public float DiscontentTarget
        {
            get { return Math.Max(0f, Math.Min(100f, DiscontentRaw)); }
        }

        public void AddDiscontent(string label, float value)
        {
            if (Math.Abs(value) < 0.05f) return;
            DiscontentRaw += value;
            DiscontentLines.Add(label + ": " + value.ToString("+0.0;-0.0", CultureInfo.InvariantCulture));
        }

        public float ScoreOf(AmbitionType type)
        {
            return Scores[(int)type];
        }

        /// <summary>Highest score wins; ties go to the lower enum value, so Content wins ties.</summary>
        public AmbitionType Best
        {
            get
            {
                int best = 0;
                for (int i = 1; i < Scores.Length; i++)
                {
                    if (Scores[i] > Scores[best]) best = i;
                }
                return (AmbitionType)best;
            }
        }
    }
}
