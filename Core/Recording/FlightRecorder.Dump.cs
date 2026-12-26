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

            if (_incidentCount > 0)
            {
                for (int idx = 0; idx < _incidentCount; idx++)
                {
                    AppendIncident(sb, _incidents[idx]);
                }
            }

            // Always dump the live recent ring buffer so manual F3 / late dumps show current state
            sb.AppendLine();
            sb.AppendLine("================ LIVE RING BUFFER (LAST 20 TICKS) ================");
            int dumpCount = Mathf.Min(20, RingSize);
            int start = (_ringHead - dumpCount + RingSize) % RingSize;
            int printed = 0;
            FrameSlot prevPrinted = null;

            for (int i = 0; i < dumpCount; i++)
            {
                FrameSlot f = _ring[(start + i) % RingSize];
                if (!f.Valid) continue;

                bool isTail = (i >= dumpCount - 6);
                if (!isTail && (i % 3 != 0))
                    continue;

                bool bossDelta = prevPrinted != null && prevPrinted.BossDebugState != f.BossDebugState;
                bool isDetail = bossDelta || (i == dumpCount - 1) || (i == dumpCount - 6);
                AppendFrame(sb, f, isDetail, i - (dumpCount - 1));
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

        private static void AppendIncident(StringBuilder sb, Incident inc)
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
            for (int i = 0; i < inc.Count; i++)
            {
                int rel = i - inc.HitIndexInArray;
                FrameSlot f = inc.Frames[i];
                bool isCritical = (rel >= -8 && rel <= 3);
                bool isNear = (rel >= -20 && rel <= 6);
                bool anomChanged = f.Anomalies != prevAnom;

                if (!isCritical && !anomChanged)
                {
                    if (isNear && (Math.Abs(rel) % 2 != 0)) continue;
                    if (!isNear && (Math.Abs(rel) % 5 != 0)) continue;
                }

                bool bossDelta = prevPrinted != null && prevPrinted.BossDebugState != f.BossDebugState;
                bool dumpObjects = bossDelta || rel == -15 || rel == -5 || rel == 0 || rel == 2 ||
                                   (anomChanged && (f.Anomalies & (AnomalyFlags.NoSafePath | AnomalyFlags.Trapped | AnomalyFlags.ParryFail | AnomalyFlags.FloorFlip)) != 0);

                AppendFrame(sb, f, dumpObjects, rel);
                prevPrinted = f;
                prevAnom = f.Anomalies;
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

        private static void AppendFrame(StringBuilder sb, FrameSlot f, bool dumpObjects, int relTick)
        {
            string tag = (relTick == 0) ? ">>>EVT" : string.Format("{0:+0;-0;0}", relTick);
            string anomStr = FormatAnomalies(f.Anomalies);

            sb.AppendFormat(
                "[{0,6} #{1} f={2} t={3:0.00} {4}] p=({5:0},{6:0}) vy={7:0.00} g/d/dk/dd={8}{9}{10}{11} inv={12} cdmg={13} col={14} | J={15}(h={16:0.00},air={17:0.00}) D={18}(t={19:0.00},g={20:0.00}) pry={21} buf={22}({23:0.00})\n",
                tag, f.Tick, f.FrameCount, f.LevelTime, f.StepSource ?? "?",
                f.PlayerPos.x, f.PlayerPos.y, f.VelYNorm,
                f.Grounded ? 1 : 0, f.Dashing ? 1 : 0, f.Ducking ? 1 : 0,
                f.IsChaliceDuckDash ? 1 : 0,
                f.IsPostHitInvuln ? 1 : 0, f.CanTakeDamage ? 1 : 0, f.ColliderStateName ?? "?",
                f.JumpState, f.JumpHoldTimer, f.TimeInAir,
                f.DashState, f.DashTimer, f.TimeSinceGroundDash,
                f.ParryControllerState ?? "?", f.BufferedInputName ?? "None", f.BufferTimer
            );

            if (f.Mode == PlayerMode.Plane)
            {
                sb.AppendFormat(
                    "   P: shrunk={0}({1},cd={2:0.00}) busy={3} prying={4}({5},cd={6:0.00}) stoned={7} tgt=({8:0},{9:0}) extF=({10:0},{11:0}) wpn={12} dmgStun={13} allowIn={14} exFire={15} exAir={16}\n",
                    f.PlaneShrunk ? 1 : 0, f.PlaneShrinkState, f.PlaneShrinkCooldown,
                    f.PlaneWeaponBusy ? 1 : 0, f.PlaneParrying ? 1 : 0, f.PlaneParryState, f.PlaneParryCooldown,
                    f.PlaneIsStoned ? 1 : 0, f.PlaneTargetPos.x, f.PlaneTargetPos.y,
                    f.PlaneExternalForce.x, f.PlaneExternalForce.y, f.ActiveWeapon,
                    f.PlaneDamageStun ? 1 : 0, f.MotorAllowInput ? 1 : 0,
                    f.WeaponExFiring ? 1 : 0, f.WeaponExAirAble ? 1 : 0
                );
            }
            else
            {
                sb.AppendFormat(
                    "   G: dblJmp={0} duckDash={1} pryCd={2}({3:0.00}) floatT={4:0.00} gravRev={5} revCtrl={6} shield={7} | wpn={8} chgT={9} sup={10:0}% bossHP={11:0}/{12:0} allowIn={13} hitState={14} gFX={15:0} aFX={16:0} exFire={17} exAir={18}\n",
                    f.ChaliceDoubleJumped ? 1 : 0, f.IsChaliceDuckDash ? 1 : 0,
                    f.ChaliceParryCooldown ? 1 : 0, f.ChaliceParryCooldownTimer,
                    f.FloatTimer, f.GravityReversed ? 1 : 0, f.ControlsReversed ? 1 : 0, f.ChaliceShieldOn ? 1 : 0,
                    f.ActiveWeapon, f.ChargeTicks, f.SuperMeter, f.BossRemainingHP, f.BossMaxHP,
                    f.MotorAllowInput ? 1 : 0, f.GroundHitState, f.GroundForceX, f.AirForceX,
                    f.WeaponExFiring ? 1 : 0, f.WeaponExAirAble ? 1 : 0
                );
            }

            sb.AppendFormat(
                "   F: solid={0} danger={1} pit={2:0} | Raw=({3:0.0},{4:0.0})->({5:0.0},{6:0.0}) btn S/J/D/L/Sup/Sw={7}{8}{9}{10}{11}{12} | pick={13} plan=[{14}] safe={15} h/p/pr={16}/{17}/{18}{19}\n",
                f.HasSolidFloor ? 1 : 0, f.FloorIsDangerous ? 1 : 0, f.PitY,
                f.RawAxisX, f.RawAxisY, f.AxisX, f.AxisY,
                f.BtnShoot ? 1 : 0, f.BtnJump ? 1 : 0, f.BtnDash ? 1 : 0, f.BtnLock ? 1 : 0, f.BtnSuper ? 1 : 0, f.BtnSwitch ? 1 : 0,
                f.ChosenAction ?? "?", f.WinnerPlan ?? "?", f.AnyGroundSafe ? 1 : 0,
                f.HazardCount, f.PlatformCount, f.ParryCount,
                string.IsNullOrEmpty(anomStr) ? "" : (" | ANOM " + anomStr)
            );

            AppendSimAudit(sb, f);

            if (f.CandidateCount > 0 && (dumpObjects || (relTick >= -4 && relTick <= 1)))
                AppendCandidates(sb, f);

            if (dumpObjects)
            {
                if (f.RootStatusCount > 0)
                    AppendRootPruneSummary(sb, f);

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
                    sb.AppendFormat("   PL[{0}]: {1} x=[{2:0}..{3:0}] top={4:0} v=({5:0},{6:0}) fall={7} dying={8} maxT={9:0.00} dieT={10:0.00}\n",
                        p, pl.Name, pl.Bounds.min.x, pl.Bounds.max.x, pl.Bounds.max.y, pl.Velocity.x, pl.Velocity.y,
                        pl.CanFallThrough ? 1 : 0, f.PlatformDying[p] ? 1 : 0, pl.PlatformMaxTime, pl.PlatformDyingAtTime);
                }

                for (int h = 0; h < f.HazardCount; h++)
                {
                    var hz = f.Hazards[h];
                    string prefix = hz.IsSynthetic ? "[SYN] " : "";
                    string shapeTag = hz.IsObb
                        ? string.Format("OBB(ang={0:0})", hz.ObbAngleRad * Mathf.Rad2Deg)
                        : (hz.IsCircle ? string.Format("CIR(r={0:0})", hz.CircleRadius) : "BOX");
                    string orbTag = hz.IsOrbiting
                        ? string.Format(" ORB(p=({0:0},{1:0}) r={2:0} w={3:0.00})", hz.OrbitRootPos.x, hz.OrbitRootPos.y, hz.OrbitRadius, hz.OrbitOmegaRad)
                        : "";
                    string bakeTag = BuildBakeFlagsString(in hz);
                    sb.AppendFormat("   Haz: {0}{1} id={2}/r{3} c=({4:0},{5:0}) sz=({6:0},{7:0}) v=({8:0},{9:0}) a=({10:0},{11:0}) {12}{13}{14}\n",
                        prefix, hz.Name, hz.InstanceId, hz.RootInstanceId,
                        hz.Bounds.center.x, hz.Bounds.center.y, hz.Bounds.size.x, hz.Bounds.size.y,
                        hz.Velocity.x, hz.Velocity.y, hz.Acceleration.x, hz.Acceleration.y,
                        shapeTag, orbTag, bakeTag);
                }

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
            bool any = false;
            for (int i = 0; i < SimAuditCount; i++)
            {
                if (f.SimAudit[i].Valid) { any = true; break; }
            }
            if (!any) return;

            sb.Append("   Sim:");
            for (int i = 0; i < SimAuditCount; i++)
            {
                var a = f.SimAudit[i];
                if (!a.Valid) continue;
                sb.AppendFormat(" +{0}t P=({1:0},{2:0}) e={3:0} g={4}/{5} d={6}/{7} vy={8:0.0}/{9:0.0} H={10:0}({11},dx={12:0},dy={13:0})",
                    a.HorizonTicks, a.PlayerDx, a.PlayerDy, a.PlayerDist,
                    a.PredGrounded ? 1 : 0, f.Grounded ? 1 : 0,
                    a.PredDashing ? 1 : 0, f.Dashing ? 1 : 0,
                    a.PredVelYNorm, f.VelYNorm,
                    a.WorstHazDist, string.IsNullOrEmpty(a.WorstHazName) ? "-" : a.WorstHazName,
                    a.WorstHazDx, a.WorstHazDy);
            }
            sb.AppendLine();
        }

        private static void AppendCandidates(StringBuilder sb, FrameSlot f)
        {
            sb.AppendLine("   TopChoices:");
            for (int c = 0; c < f.CandidateCount; c++)
            {
                var ci = f.Candidates[c];
                string hitStr = ci.AnyHit
                    ? string.Format("HIT@{0}({1}@({2:0},{3:0}) vs simP({4:0},{5:0}))",
                        ci.HitTick, string.IsNullOrEmpty(ci.KillHazardName) ? "?" : ci.KillHazardName,
                        ci.SimKillHazPos.x, ci.SimKillHazPos.y, ci.SimHitPos.x, ci.SimHitPos.y)
                    : "SAFE";

                sb.AppendFormat(
                    "     #{0} {1,-14} R=({2},{3},{4:0}) seq=[{5}] term={6}(esc={7},{8:0}) {9} minD={10:0} fall={11} onP={12} | B[sv={13:0} tc={14:0} tm={15:0} cb={16:0} ob={17:0} rs=-{18:0} ws={19:0}]\n",
                    c + 1, ci.Name, ci.SurvivalRank, ci.ConstraintRank, ci.Utility,
                    ci.PlanSequence ?? "?", ci.BestEscapePolicy, ci.EscapeWays, ci.TerminalScore,
                    hitStr, ci.MinDist, ci.FallDanger ? 1 : 0, ci.EndOnPlat ? 1 : 0,
                    ci.Breakdown.SurvivalUtil, ci.Breakdown.TacticalUtil, ci.Breakdown.TerminalUtil,
                    ci.Breakdown.CombatUtil, ci.Breakdown.ObjectiveUtil, ci.Breakdown.ResourceCost, ci.Breakdown.WarmStartBonus);
            }
        }

        private static void AppendRootPruneSummary(StringBuilder sb, FrameSlot f)
        {
            sb.Append("   Roots: ");
            for (int i = 0; i < f.RootStatusCount; i++)
            {
                var r = f.RootStatuses[i];
                if (!r.Feasible)
                {
                    sb.AppendFormat("{0}:PRUNE({1}) ", r.ActionName, r.PruneReason);
                }
                else if (r.AnyHit)
                {
                    sb.AppendFormat("{0}:({1},{2},{3:0})[HIT@{4}:{5}] ",
                        r.ActionName, r.SurvivalRank, r.ConstraintRank, r.Utility, r.HitTick,
                        string.IsNullOrEmpty(r.KillHazardName) ? "?" : r.KillHazardName);
                }
                else
                {
                    sb.AppendFormat("{0}:({1},{2},{3:0}) ",
                        r.ActionName, r.SurvivalRank, r.ConstraintRank, r.Utility);
                }
            }
            sb.AppendLine();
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