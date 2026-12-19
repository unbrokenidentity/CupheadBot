using System.IO;
using System.Text;

namespace CupheadBot
{
    public static partial class FlightRecorder
    {
        public static string DumpToFile(string reason)
        {
            var sb = new StringBuilder(16384);
            sb.AppendLine($"=== CUPHEADBOT BLACKBOX ({reason}) ===");
            sb.AppendLine($"Incidents recorded: {_incidentCount}");

            if (_incidentCount == 0)
            {
                sb.AppendLine("--- No damage incidents recorded; dumping last 40 ring frames ---");
                int start = (_ringHead - 40 + RingSize) % RingSize;
                for (int i = 0; i < 40; i++)
                {
                    FrameSlot f = _ring[(start + i) % RingSize];
                    if (f.Valid) AppendFrame(sb, f, i == 39);
                }
            }
            else
            {
                for (int idx = 0; idx < _incidentCount; idx++)
                {
                    Incident inc = _incidents[idx];
                    sb.AppendLine();
                    sb.AppendLine($"================ HIT #{inc.HitNumber}: HP {inc.HpBefore} -> {inc.HpAfter} ================");

                    for (int i = 0; i < inc.Count; i++)
                    {
                        int rel = i - inc.HitIndexInArray;
                        // Log every 5th frame far before the hit, and every single frame close to impact
                        bool isDenseWindow = (rel >= -20 && rel <= 8);
                        if (!isDenseWindow && (i % 5 != 0)) continue;

                        bool dumpObjects = (rel == -15 || rel == -8 || rel == -3 || rel == 0 || rel == 3);
                        AppendFrame(sb, inc.Frames[i], dumpObjects, rel);
                    }
                }
            }

            string path = OutputFilePath;
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        private static void AppendFrame(StringBuilder sb, FrameSlot f, bool dumpObjects, int relTick = 0)
        {
            string tag = (relTick == 0) ? ">>>HIT" : string.Format("{0:+0;-0;0}", relTick);
            sb.AppendFormat(
                "[{0,6} | t={1:0.00}] pos=({2:0.0},{3:0.0}) vyN={4:0.00} Grnd={5} Dash={6} Duck={7} Inv={8} J={9} D={10} | Floor(solid={11},danger={12},pit={13:0}) | In({14:0},{15:0} J:{16} D:{17} L:{18}) | Pick={19} (gSafe={20})\n",
                tag, f.LevelTime,
                f.PlayerPos.x, f.PlayerPos.y, f.VelYNorm,
                f.Grounded ? 1 : 0, f.Dashing ? 1 : 0, f.Ducking ? 1 : 0, f.CanTakeDamage ? 0 : 1,
                f.JumpState, f.DashState,
                f.HasSolidFloor ? 1 : 0, f.FloorIsDangerous ? 1 : 0, f.PitY,
                f.AxisX, f.AxisY, f.BtnJump ? 1 : 0, f.BtnDash ? 1 : 0, f.BtnLock ? 1 : 0,
                f.ChosenAction, f.AnyGroundSafe ? 1 : 0
            );

            if (f.CandidateCount > 0 && (relTick >= -10 && relTick <= 3))
            {
                sb.Append("   TopChoices: ");
                for (int c = 0; c < f.CandidateCount; c++)
                {
                    var ci = f.Candidates[c];
                    sb.AppendFormat("{0}[{1:0} hit={2}@{3} dist={4:0} fall={5} onP={6}] ",
                        ci.Name, ci.Score, ci.AnyHit ? 1 : 0, ci.HitTick, ci.MinDist, ci.FallDanger ? 1 : 0, ci.EndOnPlat ? 1 : 0);
                }
                sb.AppendLine();
            }

            if (dumpObjects)
            {
                for (int p = 0; p < f.PlatformCount; p++)
                {
                    var pl = f.Platforms[p];
                    sb.AppendFormat("   Plat: {0} x=[{1:0}..{2:0}] top={3:0} v=({4:0},{5:0})\n",
                        pl.Name, pl.Bounds.min.x, pl.Bounds.max.x, pl.Bounds.max.y, pl.Velocity.x, pl.Velocity.y);
                }
                for (int h = 0; h < f.HazardCount; h++)
                {
                    var hz = f.Hazards[h];
                    sb.AppendFormat("   Haz: {0} c=({1:0},{2:0}) sz=({3:0},{4:0}) v=({5:0},{6:0}) a=({7:0},{8:0}) {9}\n",
                        hz.Name, hz.Bounds.center.x, hz.Bounds.center.y, hz.Bounds.size.x, hz.Bounds.size.y,
                        hz.Velocity.x, hz.Velocity.y, hz.Acceleration.x, hz.Acceleration.y,
                        hz.IsObb ? "OBB" : (hz.IsCircle ? "CIR" : "BOX"));
                }
                for (int r = 0; r < f.ParryCount; r++)
                {
                    var pr = f.Parries[r];
                    sb.AppendFormat("   Parry: {0} c=({1:0},{2:0}) v=({3:0},{4:0})\n",
                        pr.Name, pr.Bounds.center.x, pr.Bounds.center.y, pr.Velocity.x, pr.Velocity.y);
                }
            }
        }
    }
}
