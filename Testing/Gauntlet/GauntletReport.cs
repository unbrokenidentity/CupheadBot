using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;

namespace CupheadBot
{
    internal static class GauntletReport
    {
        public static string SummaryFilePath => Path.Combine(Paths.BepInExRootPath, "CupheadBot_GauntletReport.txt");

        public static string CreateRunLogsDirectory(string runTimestamp)
        {
            string dir = Path.Combine(Path.Combine(Paths.BepInExRootPath, "GauntletLogs"), runTimestamp);
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string SaveFightBlackBox(string runDir, GauntletFightResult res)
        {
            if (string.IsNullOrEmpty(runDir) || res == null) return "";
            string fileName = string.Format("{0:00}_{1}_{2}_{3}.txt",
                res.Index + 1, res.Level, res.Mode, res.Status);
            string fullPath = Path.Combine(runDir, fileName);
            FlightRecorder.DumpToFile("Gauntlet " + res.Status + " (" + res.Level + ")", fullPath);
            res.BlackBoxPath = fullPath;
            return fullPath;
        }

        public static void WriteSummary(
            string runTimestamp,
            float timeScale,
            int totalPlanned,
            List<GauntletFightResult> results,
            bool finished)
        {
            var sb = new StringBuilder(8192);
            int passCount = 0;
            int failCount = 0;
            int otherCount = 0;
            float totalWall = 0f;

            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                totalWall += r.WallTimeSec;
                if (r.Status == "PASS") passCount++;
                else if (r.Status == "FAIL" || r.Status == "TIMEOUT") failCount++;
                else otherCount++;
            }

            sb.AppendLine("=== CUPHEADBOT GAUNTLET REPORT ===");
            sb.AppendFormat("RunId: {0} | State: {1} | TimeScale: {2:0.0}x | Progress: {3}/{4}\n",
                runTimestamp, finished ? "COMPLETED" : "IN_PROGRESS", timeScale, results.Count, totalPlanned);
            sb.AppendFormat("Summary: PASS={0}  FAIL/TO={1}  OTHER={2}  WallTime={3:0.0}s\n",
                passCount, failCount, otherCount, totalWall);
            sb.AppendLine();
            sb.AppendLine("Idx | Boss                   | Mode   | Status   | LvlT   | WallT  | HP    | Hits | BossLeft | SimErr10 P(avg/max)  | SimErr10 H(avg/max)        | Anomalies (Trp/NoSafe/PErr/HErr/PryF)");
            sb.AppendLine("----+------------------------+--------+----------+--------+--------+-------+------+----------+----------------------+----------------------------+--------------------------------------");

            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                string hpStr = string.Format("{0}/{1}", r.EndHP, r.MaxHP);
                string bossPct = r.BossMaxHP > 0.1f ? string.Format("{0,5:0.0}%", r.BossHpLeftPct) : "  n/a ";
                string pErrStr = string.Format("{0,5:0.0}/{1,5:0.0}", r.AvgSimPlayerErr, r.MaxSimPlayerErr);
                string hazName = string.IsNullOrEmpty(r.WorstSimHazName) ? "-" : r.WorstSimHazName;
                if (hazName.Length > 12) hazName = hazName.Substring(0, 12);
                string hErrStr = string.Format("{0,5:0.0}/{1,5:0.0}({2})", r.AvgSimHazErr, r.MaxSimHazErr, hazName);
                string anomStr = string.Format("{0}/{1}/{2}/{3}/{4}",
                    r.TrappedTicks, r.NoSafePathTicks, r.SimPlayerErrTicks, r.SimHazErrTicks, r.ParryFailTicks);

                sb.AppendFormat(
                    "{0,3} | {1,-22} | {2,-6} | {3,-8} | {4,5:0.0}s | {5,5:0.0}s | {6,-5} | {7,4} | {8,8} | {9,-20} | {10,-26} | {11}\n",
                    r.Index + 1, r.Level, r.Mode, r.Status,
                    r.LevelTime, r.WallTimeSec, hpStr, r.HitsTaken, bossPct,
                    pErrStr, hErrStr, anomStr);

                if (!string.IsNullOrEmpty(r.BlackBoxPath))
                    sb.AppendLine("      -> Log: " + r.BlackBoxPath);
            }

            File.WriteAllText(SummaryFilePath, sb.ToString());
        }
    }
}