using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CupheadBot
{
    public static partial class FlightRecorder
    {
        public static string DumpToFile(string reason)
        {
            return DumpToFile(reason, OutputFilePath);
        }

        public static string DumpToFile(string reason, string outputPath)
        {
            RefreshLiveAuditIfNeeded();

            var sb = new StringBuilder(65536);
            sb.AppendLine($"=== CUPHEADBOT BLACKBOX ({reason}) ===");
            sb.AppendLine($"TimestampUTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} | IncidentsRecorded: {_incidentCount}");

            AppendHeader(sb);
            AppendReflectionWarnings(sb);

            bool lastIncidentWasDeath = _incidentCount > 0 && _incidents[_incidentCount - 1].HpAfter <= 0;
            int lastPrintedTick = -1;

            if (_incidentCount > 0)
            {
                for (int idx = 0; idx < _incidentCount; idx++)
                {
                    AppendIncident(sb, _incidents[idx], ref lastPrintedTick);
                }
            }

            if (!lastIncidentWasDeath)
            {
                sb.AppendLine();
                sb.AppendLine("================ LIVE RING BUFFER (LAST 12 TICKS) ================");
                int dumpCount = Mathf.Min(12, RingSize);
                int start = (_ringHead - dumpCount + RingSize) % RingSize;
                int printed = 0;
                FrameSlot prevPrinted = null;

                for (int i = 0; i < dumpCount; i++)
                {
                    FrameSlot f = _ring[(start + i) % RingSize];
                    if (!f.Valid) continue;

                    bool isTail = (i >= dumpCount - 4);
                    if (!isTail && (i % 3 != 0))
                        continue;

                    bool bossDelta = prevPrinted != null && prevPrinted.BossDebugState != f.BossDebugState;
                    bool isDetail = bossDelta || (i == dumpCount - 1) || (i == dumpCount - 5);
                    AppendFrame(sb, f, prevPrinted, isDetail, i - (dumpCount - 1), isDetail ? 3 : 0);
                    prevPrinted = f;
                    printed++;
                }

                if (printed == 0)
                {
                    sb.AppendLine("  (No active level frames captured in ring buffer)");
                }

                if (_liveAuditCount > 0)
                {
                    AppendColliderAudit(sb, _liveAuditColliders, _liveAuditCount, "LIVE COLLIDER AUDIT (NEAREST AROUND PLAYER)");
                }
            }

            string path = string.IsNullOrEmpty(outputPath) ? OutputFilePath : outputPath;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        private static void AppendHeader(StringBuilder sb)
        {
            if (!_hasSessionHeader)
            {
                sb.AppendLine("--- HEADER: No active level scanned yet ---");
                return;
            }

            var h = _header;
            sb.AppendLine("--- SESSION & LEVEL HEADER ---");
            sb.AppendFormat(
                "Level={0} | Scene={1} | Difficulty={2} | Mode={3} | LevelTime={4:0.00}s\n",
                h.Level, string.IsNullOrEmpty(h.SceneName) ? "unknown" : h.SceneName, h.Difficulty, h.Mode, h.LevelTime);
            sb.AppendFormat(
                "Flags: DicePalace={0} (Main={1}) | Chess={2} | TowerOfPower={3} | Graveyard={4} | CamRotates={5} (RotateControls={6})\n",
                h.IsDicePalace ? 1 : 0, h.IsDicePalaceMain ? 1 : 0, h.IsChessBoss ? 1 : 0,
                h.IsTowerOfPower ? 1 : 0, h.IsGraveyard ? 1 : 0,
                h.CameraRotates ? 1 : 0, h.RotateControlsWithCamera ? 1 : 0);
            sb.AppendFormat(
                "Arena: X=[{0:0}..{1:0}] Y=[{2:0}..{3:0}] PitY={4:0} | CamRect=({5:0},{6:0} {7:0}x{8:0}) CamRotZ={9:0.0}\n",
                h.ArenaLeft, h.ArenaRight, h.ArenaGround, h.ArenaCeiling, h.PitY,
                h.CamBounds.xMin, h.CamBounds.yMin, h.CamBounds.width, h.CamBounds.height, h.CamRotZ);
            sb.AppendFormat(
                "Loadout: Chalice={0} | Primary={1} | Secondary={2} | Super={3} | Charm={4} (CurseLvl={5}) | Smoke={6} Float={7} | MaxHP={8}\n",
                h.IsChalice ? 1 : 0, h.PrimaryWeapon, h.SecondaryWeapon, h.EquippedSuper,
                h.EquippedCharm, h.CurseCharmLevel, h.HasSmokeDash ? 1 : 0, h.HasFloatCharm ? 1 : 0, h.MaxHP);
            sb.AppendFormat(
                "HintModule={0} | Timing: FixedDt={1:0.0000} CupheadDt={2:0.0000} GlobalSpeed={3:0.00} Pause={4}\n",
                string.IsNullOrEmpty(h.ActiveHintModule) ? "None" : h.ActiveHintModule,
                h.UnityFixedDelta, h.CupheadFixedDelta, h.GlobalSpeed, h.PauseState);
            sb.AppendLine("Abbrev: St=Stand WL/WR=Walk Dk=Duck JS/JF=JumpShort/Full DL/DR=Dash DDL/DDR=DuckDash Drp=Drop | Plane: H/U/D/L/R s=Shrink");
        }

        private static void AppendReflectionWarnings(StringBuilder sb)
        {
            int total = 0;
            var psWarn = PlayerScanner.GetReflectionWarnings();
            var wsWarn = WorldScanner.GetReflectionWarnings();
            var bhWarn = BossHints.GetReflectionWarnings();
            total += psWarn.Count + wsWarn.Count + bhWarn.Count;

            if (total == 0) return;

            sb.AppendLine($"--- REFLECTION WARNINGS ({total}) ---");
            for (int i = 0; i < psWarn.Count; i++) sb.AppendLine("  [PlayerScanner] " + psWarn[i]);
            for (int i = 0; i < wsWarn.Count; i++) sb.AppendLine("  [WorldScanner] " + wsWarn[i]);
            for (int i = 0; i < bhWarn.Count; i++) sb.AppendLine("  [BossHints] " + bhWarn[i]);
        }

        private static void AppendIncident(StringBuilder sb, Incident inc, ref int lastPrintedTick)
        {
            sb.AppendLine();
            sb.AppendFormat(
                "================ INCIDENT #{0} [{1}]: HP {2} -> {3} @ t={4:0.00}s (Tick={5}) ================\n",
                inc.HitNumber, inc.Kind, inc.HpBefore, inc.HpAfter, inc.TriggerTime, inc.TriggerTick);

            if (inc.HasDamageInfo)
                AppendDamageInfo(sb, in inc.DamageInfo);

            if (!string.IsNullOrEmpty(inc.BossDebugStateAtTrigger))
                sb.AppendLine("  BossStateAtTrigger: " + inc.BossDebugStateAtTrigger);

            if (inc.RawColliderCount > 0)
                AppendColliderAudit(sb, inc.RawColliders, inc.RawColliderCount, "RAW COLLIDER AUDIT AT TRIGGER");

            FrameSlot prevPrinted = null;
            AnomalyFlags prevAnom = AnomalyFlags.None;
            const AnomalyFlags CriticalAnoms = AnomalyFlags.NoSafePath | AnomalyFlags.Trapped | AnomalyFlags.ParryFail | AnomalyFlags.FloorFlip;

            for (int i = 0; i < inc.Count; i++)
            {
                int rel = i - inc.HitIndexInArray;
                FrameSlot f = inc.Frames[i];

                if (f.Tick <= lastPrintedTick && rel < -3)
                {
                    prevAnom = f.Anomalies;
                    continue;
                }

                AnomalyFlags newlyAdded = f.Anomalies & ~prevAnom & CriticalAnoms;
                bool isCriticalWindow = (rel >= -4 && rel <= 1);
                bool isSampled = (rel >= -14 && rel < -4 && (Math.Abs(rel) % 2 == 0)) ||
                                 (rel < -14 && (Math.Abs(rel) % 6 == 0));

                if (!isCriticalWindow && !isSampled && newlyAdded == AnomalyFlags.None)
                {
                    prevAnom = f.Anomalies;
                    continue;
                }

                bool bossDelta = prevPrinted != null && prevPrinted.BossDebugState != f.BossDebugState;
                bool dumpObjects = bossDelta || rel == -6 || rel == 0 ||
                                   (newlyAdded & (AnomalyFlags.FloorFlip | AnomalyFlags.ParryFail)) != 0;

                int maxCandidates = (rel == 0 || rel == -6) ? 4 : ((rel == -2 || rel == -1) ? 3 : 0);

                AppendFrame(sb, f, prevPrinted, dumpObjects, rel, maxCandidates);
                prevPrinted = f;
                prevAnom = f.Anomalies;
                if (f.Tick > lastPrintedTick)
                    lastPrintedTick = f.Tick;
            }
        }

        private static void AppendDamageInfo(StringBuilder sb, in DamageAuditInfo d)
        {
            sb.AppendFormat(
                "  DamageEvent: dmg={0:0.0} src={1} dir={2} origin=({3:0.0},{4:0.0}) stone={5:0.00} | ReceiverPre={6} CanTakePre={7} SuperInv={8} Shield={9}->{10}\n",
                d.Damage, d.Source, d.Direction, d.Origin.x, d.Origin.y, d.StoneTime,
                d.PreReceiverState, d.PreCanTakeDamage ? 1 : 0, d.PreSuperInvincible ? 1 : 0,
                d.PreChaliceShield ? 1 : 0, d.PostChaliceShield ? 1 : 0);
        }

        private static void AppendColliderAudit(StringBuilder sb, ColliderAuditEntry[] entries, int count, string title)
        {
            sb.AppendFormat("  --- {0} ({1}) ---\n", title, count);
            for (int i = 0; i < count; i++)
            {
                var c = entries[i];
                sb.AppendFormat(
                    "  [{0}] {1} id={2} lyr={3} tag={4} en={5} trig={6} dPB={7:0.0} c=({8:0},{9:0}) sz=({10:0},{11:0}) comps=[{12}]\n",
                    c.TrackedStatus, c.Name, c.InstanceId, c.LayerName,
                    string.IsNullOrEmpty(c.Tag) ? "-" : c.Tag,
                    c.Enabled ? 1 : 0, c.IsTrigger ? 1 : 0, c.DistToPlayerBounds,
                    c.Bounds.center.x, c.Bounds.center.y, c.Bounds.size.x, c.Bounds.size.y,
                    c.Components ?? "");
            }
        }

        private static void AppendFrame(StringBuilder sb, FrameSlot f, FrameSlot prevPrinted, bool dumpObjects, int relTick, int maxCandidates)
        {
            string tag = (relTick == 0) ? ">>>EVT" : string.Format("{0:+0;-0;0}", relTick);
            string anomStr = FormatAnomalies(f.Anomalies);
            bool firstOrModeChange = prevPrinted == null || prevPrinted.Mode != f.Mode;

            sb.AppendFormat(
                "[{0,6} #{1} t={2:0.00} {3}] p=({4:0},{5:0}) vy={6:0.00} g/d/dk/dd={7}{8}{9}{10} inv={11} cdmg={12} col={13} | J={14}",
                tag, f.Tick, f.LevelTime, f.StepSource ?? "?",
                f.PlayerPos.x, f.PlayerPos.y, f.VelYNorm,
                f.Grounded ? 1 : 0, f.Dashing ? 1 : 0, f.Ducking ? 1 : 0,
                f.IsChaliceDuckDash ? 1 : 0,
                f.IsPostHitInvuln ? 1 : 0, f.CanTakeDamage ? 1 : 0, f.ColliderStateName ?? "?",
                f.JumpState
            );
            if (f.JumpHoldTimer > 0.001f || f.TimeInAir > 0.001f)
                sb.AppendFormat("(h={0:0.00},air={1:0.00})", f.JumpHoldTimer, f.TimeInAir);

            sb.AppendFormat(" D={0}", f.DashState);
            if (f.DashTimer > 0.001f || f.TimeSinceGroundDash < 5f)
                sb.AppendFormat("(t={0:0.00},g={1:0.00})", f.DashTimer, f.TimeSinceGroundDash);

            if (f.ParryControllerState != "Ready" && f.ParryControllerState != "None")
                sb.AppendFormat(" pry={0}", f.ParryControllerState);
            if (f.BufferTimer < 1f && f.BufferedInputName != "None")
                sb.AppendFormat(" buf={0}({1:0.00})", f.BufferedInputName, f.BufferTimer);
            sb.AppendLine();

            if (f.Mode == PlayerMode.Plane)
            {
                sb.AppendFormat("   P: tgt=({0:0},{1:0})", f.PlaneTargetPos.x, f.PlaneTargetPos.y);
                if (firstOrModeChange || prevPrinted.ActiveWeapon != f.ActiveWeapon)
                    sb.AppendFormat(" wpn={0}", f.ActiveWeapon);
                if (firstOrModeChange || Mathf.Abs(prevPrinted.BossRemainingHP - f.BossRemainingHP) > 0.5f)
                    sb.AppendFormat(" bossHP={0:0}/{1:0}", f.BossRemainingHP, f.BossMaxHP);
                if (f.PlaneShrunk || f.PlaneShrinkState != PlanePlayerAnimationController.ShrinkStates.Ready)
                    sb.AppendFormat(" shr={0}({1},cd={2:0.00})", f.PlaneShrunk ? 1 : 0, f.PlaneShrinkState, f.PlaneShrinkCooldown);
                if (f.PlaneWeaponBusy) sb.Append(" busy=1");
                if (f.PlaneParrying || f.PlaneParryState != PlanePlayerParryController.ParryState.Ready)
                    sb.AppendFormat(" pry={0}({1},cd={2:0.00})", f.PlaneParrying ? 1 : 0, f.PlaneParryState, f.PlaneParryCooldown);
                if (f.PlaneIsStoned) sb.Append(" stoned=1");
                if (f.PlaneExternalForce.sqrMagnitude > 0.1f)
                    sb.AppendFormat(" extF=({0:0},{1:0})", f.PlaneExternalForce.x, f.PlaneExternalForce.y);
                if (f.PlaneDamageStun) sb.Append(" dmgStun=1");
                if (!f.MotorAllowInput) sb.Append(" allowIn=0");
                if (f.WeaponExFiring) sb.Append(" exFire=1");
                sb.AppendLine();
            }
            else
            {
                sb.Append("   G:");
                bool hasGContent = false;
                if (firstOrModeChange || prevPrinted.ActiveWeapon != f.ActiveWeapon)
                {
                    sb.AppendFormat(" wpn={0}", f.ActiveWeapon);
                    hasGContent = true;
                }
                if (firstOrModeChange || Mathf.Abs(prevPrinted.SuperMeter - f.SuperMeter) >= 1f)
                {
                    sb.AppendFormat(" sup={0:0}%", f.SuperMeter);
                    hasGContent = true;
                }
                if (firstOrModeChange || Mathf.Abs(prevPrinted.BossRemainingHP - f.BossRemainingHP) > 0.5f)
                {
                    sb.AppendFormat(" bossHP={0:0}/{1:0}", f.BossRemainingHP, f.BossMaxHP);
                    hasGContent = true;
                }
                if (f.ChaliceDoubleJumped) { sb.Append(" dblJmp=1"); hasGContent = true; }
                if (f.ChaliceParryCooldown) { sb.AppendFormat(" pryCd={0:0.00}", f.ChaliceParryCooldownTimer); hasGContent = true; }
                if (f.FloatTimer > 0.001f) { sb.AppendFormat(" floatT={0:0.00}", f.FloatTimer); hasGContent = true; }
                if (f.GravityReversed) { sb.Append(" gravRev=1"); hasGContent = true; }
                if (f.ControlsReversed) { sb.Append(" revCtrl=1"); hasGContent = true; }
                if (f.ChaliceShieldOn) { sb.Append(" shield=1"); hasGContent = true; }
                if (f.ChargeTicks > 0) { sb.AppendFormat(" chgT={0}", f.ChargeTicks); hasGContent = true; }
                if (!f.MotorAllowInput) { sb.Append(" allowIn=0"); hasGContent = true; }
                if (f.GroundHitState != LevelPlayerMotor.HitManager.State.Inactive)
                {
                    sb.AppendFormat(" hit={0}", f.GroundHitState);
                    hasGContent = true;
                }
                if (Mathf.Abs(f.GroundForceX) > 0.5f) { sb.AppendFormat(" gFX={0:0}", f.GroundForceX); hasGContent = true; }
                if (Mathf.Abs(f.AirForceX) > 0.5f) { sb.AppendFormat(" aFX={0:0}", f.AirForceX); hasGContent = true; }
                if (f.WeaponExFiring) { sb.Append(" exFire=1"); hasGContent = true; }
                if (!f.WeaponExAirAble) { sb.Append(" exAir=0"); hasGContent = true; }
                if (!hasGContent) sb.Append(" -");
                sb.AppendLine();
            }

            sb.Append("   F:");
            if (firstOrModeChange ||
                prevPrinted.HasSolidFloor != f.HasSolidFloor ||
                prevPrinted.FloorIsDangerous != f.FloorIsDangerous ||
                Mathf.Abs(prevPrinted.PitY - f.PitY) > 1f)
            {
                sb.AppendFormat(" solid={0} danger={1} pit={2:0} |", f.HasSolidFloor ? 1 : 0, f.FloorIsDangerous ? 1 : 0, f.PitY);
            }

            if (Mathf.Abs(f.RawAxisX - f.AxisX) > 0.01f || Mathf.Abs(f.RawAxisY - f.AxisY) > 0.01f)
                sb.AppendFormat(" Raw=({0:0.0},{1:0.0})->({2:0.0},{3:0.0})", f.RawAxisX, f.RawAxisY, f.AxisX, f.AxisY);
            else
                sb.AppendFormat(" In=({0:0.0},{1:0.0})", f.AxisX, f.AxisY);

            AppendCompactButtons(sb, f);

            string abbrevPick = AbbrevAction(f.ChosenAction);
            string abbrevPlan = AbbrevPlan(f.WinnerPlan);
            bool showPick = string.IsNullOrEmpty(abbrevPlan) ||
                            (!abbrevPlan.StartsWith(abbrevPick) && !abbrevPick.EndsWith("*"));
            if (showPick)
                sb.AppendFormat(" | pick={0}", abbrevPick);
            sb.AppendFormat(" plan=[{0}] safe={1} h/p/pr={2}/{3}/{4}",
                abbrevPlan, f.AnyGroundSafe ? 1 : 0, f.HazardCount, f.PlatformCount, f.ParryCount);
            if (!string.IsNullOrEmpty(anomStr))
                sb.Append(" | ANOM ").Append(anomStr);
            sb.AppendLine();

            AppendSimAudit(sb, f);

            if (f.CandidateCount > 0 && maxCandidates > 0)
                AppendCandidates(sb, f, maxCandidates);

            if (dumpObjects)
            {
                if (f.RootStatusCount > 0)
                    AppendRootPruneSummary(sb, f, relTick == 0);

                sb.AppendFormat("   PB: c=({0:0.0},{1:0.0}) sz=({2:0.0},{3:0.0})\n",
                    f.PlayerBounds.center.x, f.PlayerBounds.center.y, f.PlayerBounds.size.x, f.PlayerBounds.size.y);

                if (!string.IsNullOrEmpty(f.BossDebugState))
                    sb.AppendLine("   BossState: " + f.BossDebugState);

                AppendHintsSummary(sb, in f.Hints);

                if (f.HazardCount > 0)
                    AppendClosestHazardToPlayerBounds(sb, f);

                for (int p = 0; p < f.PlatformCount; p++)
                {
                    var pl = f.Platforms[p];
                    sb.AppendFormat("   PL[{0}]: {1} x=[{2:0}..{3:0}] top={4:0} v=({5:0},{6:0}) fall={7} dying={8}",
                        p, pl.Name, pl.Bounds.min.x, pl.Bounds.max.x, pl.Bounds.max.y, pl.Velocity.x, pl.Velocity.y,
                        pl.CanFallThrough ? 1 : 0, f.PlatformDying[p] ? 1 : 0);
                    if (pl.PlatformMaxTime > 0f) sb.AppendFormat(" maxT={0:0.00}", pl.PlatformMaxTime);
                    if (pl.PlatformDyingAtTime > 0f) sb.AppendFormat(" dieT={0:0.00}", pl.PlatformDyingAtTime);
                    sb.AppendLine();
                }

                AppendDumpHazards(sb, f);

                for (int r = 0; r < f.ParryCount; r++)
                {
                    var pr = f.Parries[r];
                    sb.AppendFormat("   Pr: {0} r={1} c=({2:0},{3:0}) ext=({4:0},{5:0}) v=({6:0},{7:0}) sw={8} cir={9}\n",
                        pr.Name, pr.RootInstanceId, pr.Bounds.center.x, pr.Bounds.center.y,
                        pr.Bounds.extents.x, pr.Bounds.extents.y, pr.Velocity.x, pr.Velocity.y,
                        pr.IsParrySwitch ? 1 : 0, pr.IsCircle ? 1 : 0);
                }
            }
        }

        private static void AppendSimAudit(StringBuilder sb, FrameSlot f)
        {
            int highestValid = -1;
            for (int i = SimAuditCount - 1; i >= 0; i--)
            {
                if (f.SimAudit[i].Valid) { highestValid = i; break; }
            }
            if (highestValid < 0) return;

            sb.Append("   Sim:");
            for (int i = 0; i < SimAuditCount; i++)
            {
                var a = f.SimAudit[i];
                if (!a.Valid) continue;

                bool stateMismatch = a.PredGrounded != f.Grounded ||
                                     a.PredDashing != f.Dashing ||
                                     Mathf.Abs(a.PredVelYNorm - f.VelYNorm) > 0.25f;
                bool errHigh = a.PlayerDist > 6f || a.WorstHazDist > 15f || stateMismatch;
                if (i != highestValid && !errHigh)
                    continue;

                sb.AppendFormat(" +{0}t P=({1:0},{2:0})e{3:0}", a.HorizonTicks, a.PlayerDx, a.PlayerDy, a.PlayerDist);
                if (stateMismatch)
                {
                    sb.AppendFormat(" g={0}/{1} d={2}/{3} vy={4:0.0}/{5:0.0}",
                        a.PredGrounded ? 1 : 0, f.Grounded ? 1 : 0,
                        a.PredDashing ? 1 : 0, f.Dashing ? 1 : 0,
                        a.PredVelYNorm, f.VelYNorm);
                }
                sb.AppendFormat(" H={0:0}({1},{2:0},{3:0})",
                    a.WorstHazDist, string.IsNullOrEmpty(a.WorstHazName) ? "-" : a.WorstHazName,
                    a.WorstHazDx, a.WorstHazDy);
            }
            sb.AppendLine();
        }

        private static void AppendCandidates(StringBuilder sb, FrameSlot f, int maxCandidates)
        {
            sb.AppendLine("   TopChoices:");
            int count = Mathf.Min(f.CandidateCount, maxCandidates);
            for (int c = 0; c < count; c++)
            {
                var ci = f.Candidates[c];
                string hitStr = ci.AnyHit
                    ? string.Format("HIT@{0}({1}@({2:0},{3:0})vs({4:0},{5:0}))",
                        ci.HitTick, string.IsNullOrEmpty(ci.KillHazardName) ? "?" : ci.KillHazardName,
                        ci.SimKillHazPos.x, ci.SimKillHazPos.y, ci.SimHitPos.x, ci.SimHitPos.y)
                    : "SAFE";

                sb.AppendFormat(
                    "     #{0} {1,-4} R=({2},{3},{4:0}) [{5}] tm={6}(e{7},{8:0}) {9} d={10:0} f={11} P={12} ",
                    c + 1, AbbrevAction(ci.Name), ci.SurvivalRank, ci.ConstraintRank, ci.Utility,
                    AbbrevPlan(ci.PlanSequence), ci.BestEscapePolicy, ci.EscapeWays, ci.TerminalScore,
                    hitStr, ci.MinDist, ci.FallDanger ? 1 : 0, ci.EndOnPlat ? 1 : 0);
                AppendCompactBreakdown(sb, in ci.Breakdown);
                sb.AppendLine();
            }
        }

        private static void AppendRootPruneSummary(StringBuilder sb, FrameSlot f, bool includePruneReasons)
        {
            sb.Append("   Roots: ");
            var prunedSb = new StringBuilder(64);
            for (int i = 0; i < f.RootStatusCount; i++)
            {
                var r = f.RootStatuses[i];
                string name = AbbrevAction(r.ActionName);
                if (!r.Feasible)
                {
                    if (prunedSb.Length > 0) prunedSb.Append(',');
                    if (includePruneReasons)
                        prunedSb.AppendFormat("{0}({1})", name, r.PruneReason);
                    else
                        prunedSb.Append(name);
                }
                else if (r.AnyHit)
                {
                    sb.AppendFormat("{0}:({1},{2},{3:0})[HIT@{4}:{5}] ",
                        name, r.SurvivalRank, r.ConstraintRank, r.Utility, r.HitTick,
                        string.IsNullOrEmpty(r.KillHazardName) ? "?" : r.KillHazardName);
                }
                else
                {
                    sb.AppendFormat("{0}:({1},{2},{3:0}) ",
                        name, r.SurvivalRank, r.ConstraintRank, r.Utility);
                }
            }
            if (prunedSb.Length > 0)
                sb.Append("Pruned:[").Append(prunedSb.ToString()).Append(']');
            sb.AppendLine();
        }

        private static void AppendDumpHazards(StringBuilder sb, FrameSlot f)
        {
            if (f.HazardCount <= 0) return;

            const int MaxDumpHazards = 10;
            Vector2 pCenter = f.PlayerBounds.center;
            Vector2 pHalf = f.PlayerBounds.extents;
            bool[] picked = new bool[f.HazardCount];
            int printed = 0;

            for (int h = 0; h < f.HazardCount && printed < MaxDumpHazards; h++)
            {
                var hz = f.Hazards[h];
                bool mustInclude = hz.IsSynthetic;
                if (!mustInclude)
                {
                    for (int c = 0; c < f.CandidateCount; c++)
                    {
                        if (f.Candidates[c].AnyHit && f.Candidates[c].KillHazardId == hz.RootInstanceId)
                        {
                            mustInclude = true;
                            break;
                        }
                    }
                }
                if (mustInclude)
                {
                    picked[h] = true;
                    AppendSingleHazardLine(sb, in hz);
                    printed++;
                }
            }

            while (printed < MaxDumpHazards && printed < f.HazardCount)
            {
                float bestDist = float.MaxValue;
                int bestIdx = -1;
                for (int h = 0; h < f.HazardCount; h++)
                {
                    if (picked[h]) continue;
                    var hz = f.Hazards[h];
                    Vector2 hc = hz.HasSmoothRoot
                        ? hz.RootSmoothPos + hz.RootLocalOffset
                        : (hz.IsObb ? hz.ObbCenter : (Vector2)hz.Bounds.center);
                    float d = CollisionMath.DistanceToEntity(pCenter, pHalf, in hz, hc);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = h;
                    }
                }
                if (bestIdx < 0) break;
                picked[bestIdx] = true;
                AppendSingleHazardLine(sb, in f.Hazards[bestIdx]);
                printed++;
            }

            if (f.HazardCount > printed)
                sb.AppendFormat("   Haz: (+{0} far hazards omitted)\n", f.HazardCount - printed);
        }

        private static void AppendSingleHazardLine(StringBuilder sb, in TrackedEntity hz)
        {
            string prefix = hz.IsSynthetic ? "[SYN] " : "";
            string shapeTag = hz.IsObb
                ? string.Format(" OBB({0:0})", hz.ObbAngleRad * Mathf.Rad2Deg)
                : (hz.IsCircle ? string.Format(" CIR({0:0})", hz.CircleRadius) : "");
            string orbTag = hz.IsOrbiting
                ? string.Format(" ORB(p=({0:0},{1:0}) r={2:0} w={3:0.00})", hz.OrbitRootPos.x, hz.OrbitRootPos.y, hz.OrbitRadius, hz.OrbitOmegaRad)
                : "";
            string bakeTag = BuildBakeFlagsString(in hz);

            sb.AppendFormat("   Haz: {0}{1} id={2}/r{3} c=({4:0},{5:0}) sz=({6:0},{7:0}) v=({8:0},{9:0})",
                prefix, hz.Name, hz.InstanceId, hz.RootInstanceId,
                hz.Bounds.center.x, hz.Bounds.center.y, hz.Bounds.size.x, hz.Bounds.size.y,
                hz.Velocity.x, hz.Velocity.y);
            if (hz.Acceleration.sqrMagnitude > 1f)
                sb.AppendFormat(" a=({0:0},{1:0})", hz.Acceleration.x, hz.Acceleration.y);
            sb.Append(shapeTag).Append(orbTag).Append(bakeTag).AppendLine();
        }

        private static void AppendCompactBreakdown(StringBuilder sb, in ScoreBreakdown b)
        {
            sb.Append("B[");
            bool any = false;
            AppendBreakdownTerm(sb, "sv", b.SurvivalUtil, ref any);
            AppendBreakdownTerm(sb, "tc", b.TacticalUtil, ref any);
            AppendBreakdownTerm(sb, "tm", b.TerminalUtil, ref any);
            AppendBreakdownTerm(sb, "cb", b.CombatUtil, ref any);
            AppendBreakdownTerm(sb, "ob", b.ObjectiveUtil, ref any);
            if (Mathf.RoundToInt(b.ResourceCost) != 0)
            {
                if (any) sb.Append(' ');
                sb.AppendFormat("rs=-{0:0}", b.ResourceCost);
                any = true;
            }
            AppendBreakdownTerm(sb, "ws", b.WarmStartBonus, ref any);
            if (!any) sb.Append('0');
            sb.Append(']');
        }

        private static void AppendBreakdownTerm(StringBuilder sb, string label, float val, ref bool any)
        {
            int r = Mathf.RoundToInt(val);
            if (r == 0) return;
            if (any) sb.Append(' ');
            sb.AppendFormat("{0}={1}", label, r);
            any = true;
        }

        private static void AppendCompactButtons(StringBuilder sb, FrameSlot f)
        {
            sb.Append(" btn=");
            bool any = false;
            if (f.BtnShoot) { sb.Append('S'); any = true; }
            if (f.BtnJump) { if (any) sb.Append(','); sb.Append('J'); any = true; }
            if (f.BtnDash) { if (any) sb.Append(','); sb.Append('D'); any = true; }
            if (f.BtnLock) { if (any) sb.Append(','); sb.Append('L'); any = true; }
            if (f.BtnSuper) { if (any) sb.Append(','); sb.Append("Sup"); any = true; }
            if (f.BtnSwitch) { if (any) sb.Append(','); sb.Append("Sw"); any = true; }
            if (!any) sb.Append('-');
        }

        private static string AbbrevPlan(string seq)
        {
            if (string.IsNullOrEmpty(seq)) return "?";
            string[] parts = seq.Split('>');
            var sb = new StringBuilder(32);
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append('>');
                sb.Append(AbbrevAction(parts[i]));
            }
            return sb.ToString();
        }

        private static string AbbrevAction(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            bool cached = name[name.Length - 1] == '*';
            string key = cached ? name.Substring(0, name.Length - 1) : name;
            string shortName;
            switch (key)
            {
                case "Stand": shortName = "St"; break;
                case "WalkLeft": shortName = "WL"; break;
                case "WalkRight": shortName = "WR"; break;
                case "Duck": shortName = "Dk"; break;
                case "JumpShort": shortName = "JS"; break;
                case "JumpFull": shortName = "JF"; break;
                case "JumpShortLeft": shortName = "JSL"; break;
                case "JumpShortRight": shortName = "JSR"; break;
                case "JumpFullLeft": shortName = "JFL"; break;
                case "JumpFullRight": shortName = "JFR"; break;
                case "DashLeft": shortName = "DL"; break;
                case "DashRight": shortName = "DR"; break;
                case "DuckDashLeft": shortName = "DDL"; break;
                case "DuckDashRight": shortName = "DDR"; break;
                case "DropPlatform": shortName = "Drp"; break;
                case "Hold": shortName = "H"; break;
                case "Up": shortName = "U"; break;
                case "Down": shortName = "D"; break;
                case "Left": shortName = "L"; break;
                case "Right": shortName = "R"; break;
                case "UpLeft": shortName = "UL"; break;
                case "UpRight": shortName = "UR"; break;
                case "DownLeft": shortName = "DL"; break;
                case "DownRight": shortName = "DR"; break;
                case "ShrinkHold": shortName = "sH"; break;
                case "ShrinkUp": shortName = "sU"; break;
                case "ShrinkDown": shortName = "sD"; break;
                case "ShrinkLeft": shortName = "sL"; break;
                case "ShrinkRight": shortName = "sR"; break;
                case "ShrinkUpLeft": shortName = "sUL"; break;
                case "ShrinkUpRight": shortName = "sUR"; break;
                case "ShrinkDownLeft": shortName = "sDL"; break;
                case "ShrinkDownRight": shortName = "sDR"; break;
                default: shortName = key; break;
            }
            return cached ? (shortName + "*") : shortName;
        }

        private static void AppendHintsSummary(StringBuilder sb, in TacticalHints h)
        {
            sb.Append("   Hints:");
            if (h.HasPreferredX) sb.AppendFormat(" PrefX={0:0}", h.PreferredX);
            if (h.HasPreferredY) sb.AppendFormat(" PrefY={0:0}", h.PreferredY);
            if (h.HasSafeBounds) sb.AppendFormat(" Safe=[{0:0}..{1:0}]", h.SafeLeft, h.SafeRight);
            if (h.PreferHighPlatforms) sb.Append(" High=1");
            if (h.PreferLowPlatforms) sb.Append(" Low=1");
            if (h.PreferDuck) sb.Append(" Duck=1");
            if (h.HoldFire) sb.Append(" HoldFire=1");
            if (h.ForceFloorDangerous) sb.Append(" ForceDanger=1");
            if (h.FloorTouchIsHazard) sb.Append(" FloorTouchHaz=1");
            if (h.ClampHazardsToArena) sb.Append(" ClampHaz=1");
            if (h.WallMarginOverride > 0f) sb.AppendFormat(" WallMarg={0:0}", h.WallMarginOverride);
            if (h.WallPenaltyScale > 0f) sb.AppendFormat(" WallScale={0:0.0}", h.WallPenaltyScale);
            if (h.PreemptJumpDist > 0f) sb.AppendFormat(" PreJump={0:0}", h.PreemptJumpDist);
            if (h.MinParryWallDist > 0f) sb.AppendFormat(" MinPryWall={0:0}", h.MinParryWallDist);
            if (h.PreferParries) sb.Append(" PrefParry=1");
            if (h.ChessParryFromAboveOnly) sb.Append(" ChessAbove=1");
            if (h.DeferParrySwitches) sb.Append(" DeferSw=1");
            if (h.HasPendingParrySwitch) sb.AppendFormat(" PendSw=({0:0},{1:0})", h.PendingParrySwitchPos.x, h.PendingParrySwitchPos.y);
            if (h.HasJumpTarget) sb.AppendFormat(" JmpTgt=({0:0},{1:0})", h.JumpTargetPos.x, h.JumpTargetPos.y);
            for (int i = 0; i < h.AvoidColumnCount; i++)
            {
                if (h.GetAvoidColumn(i, out float ax, out float ahw))
                    sb.AppendFormat(" AvoidX=({0:0}+-{1:0})", ax, ahw);
            }
            for (int i = 0; i < h.AvoidPlaneYCount; i++)
            {
                if (h.GetAvoidPlaneY(i, out float ay, out float ahh))
                    sb.AppendFormat(" AvoidY=({0:0}+-{1:0})", ay, ahh);
            }
            sb.AppendLine();
        }

        private static string BuildBakeFlagsString(in TrackedEntity hz)
        {
            if (!hz.IsExactProjectile && !hz.IsSineProjectile && !hz.IsHoming && !hz.BounceInArena &&
                hz.MaxVelPredictT == 0f && hz.MaxAccPredictT == 0f && !hz.ClampToArenaX && !hz.StopAtGroundY &&
                hz.ActiveFromDelay <= 0f && hz.ActiveUntilTime <= 0f && !hz.HasSmoothRoot && hz.ExpandXMax <= 0f)
            {
                return "";
            }

            var sb = new StringBuilder(64);
            sb.Append(" [");
            if (hz.IsExactProjectile) sb.Append("EXACT ");
            if (hz.IsSineProjectile) sb.AppendFormat("SINE(w={0:0.0},sz={1:0.0}) ", hz.SineOmega, hz.SineSize);
            if (hz.IsHoming) sb.AppendFormat("HOM(spd={0:0},rot={1:0}) ", hz.HomingSpeed, hz.HomingRotSpeed);
            if (hz.BounceInArena) sb.Append("BOUNCE ");
            if (hz.HasSmoothRoot) sb.Append("SMOOTH ");
            if (hz.ClampToArenaX) sb.AppendFormat("CLAMPX({0:0}) ", hz.ClampPadX);
            if (hz.StopAtGroundY) sb.AppendFormat("STOPGND(y={0:0},vx={1:0}) ", hz.GroundStopCenterY, hz.PostLandVelX);
            if (hz.MaxVelPredictT != 0f) sb.AppendFormat("maxVT={0:0.00} ", hz.MaxVelPredictT);
            if (hz.MaxAccPredictT != 0f) sb.AppendFormat("maxAT={0:0.00} ", hz.MaxAccPredictT);
            if (hz.ActiveFromDelay > 0f) sb.AppendFormat("from+{0:0.00}s ", hz.ActiveFromDelay);
            if (hz.ActiveUntilTime > 0f) sb.AppendFormat("until+{0:0.00}s ", hz.ActiveUntilTime);
            if (hz.ExpandXMax > 0f) sb.AppendFormat("expX={0:0} ", hz.ExpandXMax);
            sb.Append(']');
            return sb.ToString();
        }

        private static void AppendClosestHazardToPlayerBounds(StringBuilder sb, FrameSlot f)
        {
            Vector2 pCenter = f.PlayerBounds.center;
            Vector2 pHalf = f.PlayerBounds.extents;
            float bestDist = float.MaxValue;
            string bestName = "";

            for (int h = 0; h < f.HazardCount; h++)
            {
                var hz = f.Hazards[h];
                Vector2 hc = hz.HasSmoothRoot
                    ? hz.RootSmoothPos + hz.RootLocalOffset
                    : (hz.IsObb ? hz.ObbCenter : (Vector2)hz.Bounds.center);
                float d = CollisionMath.DistanceToEntity(pCenter, pHalf, in hz, hc);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestName = hz.Name;
                }
            }

            if (bestDist < float.MaxValue)
                sb.AppendFormat("   ClosestToPB: {0} d={1:0.0}\n", bestName, bestDist);
        }

        private static string FormatAnomalies(AnomalyFlags flags)
        {
            if (flags == AnomalyFlags.None) return "";
            var sb = new StringBuilder(48);
            if ((flags & AnomalyFlags.Trapped) != 0) sb.Append("TRAPPED|");
            if ((flags & AnomalyFlags.NoSafePath) != 0) sb.Append("NO_SAFE_PATH|");
            if ((flags & AnomalyFlags.SimPlayerErr) != 0) sb.Append("SIM_PLAYER_ERR|");
            if ((flags & AnomalyFlags.SimHazErr) != 0) sb.Append("SIM_HAZ_ERR|");
            if ((flags & AnomalyFlags.ParryFail) != 0) sb.Append("PARRY_FAIL|");
            if ((flags & AnomalyFlags.FloorFlip) != 0) sb.Append("FLOOR_FLIP|");
            if (sb.Length > 0) sb.Length--;
            return sb.ToString();
        }
    }
}