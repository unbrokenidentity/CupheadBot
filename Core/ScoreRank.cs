namespace CupheadBot
{
    // Lexicographic score: survival and hard tactical constraints always dominate
    // positioning, objectives and resource costs.
    public struct ScoreRank
    {
        public int Survival;
        public int Constraints;
        public float Utility;

        public static readonly ScoreRank Worst = new ScoreRank(int.MinValue, int.MinValue, float.NegativeInfinity);

        public ScoreRank(int survival, int constraints, float utility)
        {
            Survival = survival;
            Constraints = constraints;
            Utility = utility;
        }

        public bool IsBetterThan(in ScoreRank other)
        {
            if (Survival != other.Survival) return Survival > other.Survival;
            if (Constraints != other.Constraints) return Constraints > other.Constraints;
            return Utility > other.Utility;
        }

        public static bool operator >(ScoreRank a, ScoreRank b)
        {
            return a.IsBetterThan(in b);
        }

        public static bool operator <(ScoreRank a, ScoreRank b)
        {
            return b.IsBetterThan(in a);
        }

        public ScoreRank WithUtility(float delta)
        {
            return new ScoreRank(Survival, Constraints, Utility + delta);
        }

        public float ToDisplayScore()
        {
            return Survival * 1000000f + Constraints * 100000f + Utility;
        }
    }
}