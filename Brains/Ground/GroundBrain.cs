using System.Runtime.CompilerServices;
using UnityEngine;

namespace CupheadBot
{
    public static class GroundBrain
    {
        private const float JumpHoldMax = 0.16f;
        public const int MaxAltPaths = 4;

        public static readonly Vector2[] PredictedPath = new Vector2[GroundManeuvers.TotalHorizon];
        public static readonly bool[] PredictedGrounded = new bool[GroundManeuvers.TotalHorizon];
        public static readonly bool[] PredictedDashing = new bool[GroundManeuvers.TotalHorizon];
        public static readonly float[] PredictedVelYNorm = new float[GroundManeuvers.TotalHorizon];
        public static readonly Vector2[][] AltPaths = new Vector2[MaxAltPaths][];
        public static readonly bool[] AltPathHits = new bool[MaxAltPaths];
        public static int AltPathCount = 0;

        public static string LastAction = "None";
        public static string LastPlanSequence = "";
        public static float LastScore = 0f;
        public static bool LastAnyGroundSafe = false;
        public static readonly CandidateInfo[] LastCandidates = new CandidateInfo[5];
        public static int LastCandidateCount = 0;
        public static readonly RootBranchInfo[] LastRootStatuses = new RootBranchInfo[18];
        public static int LastRootStatusCount = 0;
        public static bool LastJumpOut, LastDashOut, LastLockOut, LastSuperOut;
        public static bool LastShootOut, LastSwitchOut;
        public static float LastRawAxisX, LastRawAxisY;

        private static GroundManeuver _lastManeuver = GroundManeuver.Stand;
        private static SimResult _lastBestResult;
        private static bool _wasJumpPressed = false;
        private static bool _wasDashPressed = false;
        private static bool _wasSuperPressed = false;

        public static void ResetState()
        {
            _lastManeuver = GroundManeuver.Stand;
            _lastBestResult = default(SimResult);
            _wasJumpPressed = false;
            _wasDashPressed = false;
            _wasSuperPressed = false;
            LastAction = "None";
            LastPlanSequence = "";
            LastScore = 0f;
            LastAnyGroundSafe = false;
            LastCandidateCount = 0;
            LastRootStatusCount = 0;
            AltPathCount = 0;
            LastJumpOut = LastDashOut = LastLockOut = LastSuperOut = LastShootOut = LastSwitchOut = false;
            LastRawAxisX = LastRawAxisY = 0f;
            GroundPlanner.ResetState();
            GroundCombat.ResetState();
        }

        static GroundBrain()
        {
            for (int i = 0; i < MaxAltPaths; i++)
                AltPaths[i] = new Vector2[GroundManeuvers.TotalHorizon];
        }

        public static void Decide(WorldState state)
        {
            Decide(state, CupheadTime.FixedDelta);
        }

        public static void Decide(WorldState state, float dt)
        {
            dt = Mathf.Max(dt, 0.008f);
            float arenaCenterX = (state.ArenaLeft + state.ArenaRight) * 0.5f;

            int currentPlatIdx = FindStandingPlatformIndex(state, state.PlayerPos);
            bool onDyingPlat = currentPlatIdx >= 0 && BossHints.IsPlatformDying(state, currentPlatIdx);
            bool onFallThrough = currentPlatIdx >= 0 && state.Platforms[currentPlatIdx].CanFallThrough;
            float lowestPlatY = GetLowestPlatformY(state);
            float bestSafePlatX = GroundScorer.FindBestPlatformX(state, arenaCenterX);

            GroundManeuver chosen = GroundPlanner.Plan(
                state,
                dt,
                arenaCenterX,
                bestSafePlatX,
                lowestPlatY,
                currentPlatIdx,
                onDyingPlat,
                onFallThrough,
                _lastManeuver,
                out SimResult bestResult,
                out float bestScore,
                out bool anyGroundSafe,
                PredictedPath);

            _lastManeuver = chosen;
            LastAction = chosen.ToString();
            LastScore = bestScore;
            _lastBestResult = bestResult;
            LastAnyGroundSafe = anyGroundSafe;

            bool isInvulnSuper = state.EquippedSuper == Super.level_super_invincible ||
                                 state.EquippedSuper == Super.level_super_chalice_shield;
            bool panicSuper = bestResult.AnyHit && bestResult.FirstHitTick <= 10 &&
                              !state.IsPostHitInvuln && !state.ChaliceShieldOn &&
                              state.SuperMeter >= 50f && state.EquippedCharm != Charm.charm_EX &&
                              IsGroundPanicSuperArt(state.EquippedSuper) &&
                              (!state.FloorIsDangerous || isInvulnSuper || state.PlayerHP <= 1);

            ApplyControls(
                state,
                chosen,
                dt,
                !bestResult.AnyHit,
                bestResult.PlannedParryOnTick0,
                bestResult.EndFallingOverDanger,
                bestResult.MinHazardDist,
                panicSuper);
        }

        public static void StepCached(WorldState state, int tickOffset)
        {
            StepCached(state, tickOffset, CupheadTime.FixedDelta);
        }

        public static void StepCached(WorldState state, int tickOffset, float dt)
        {
            dt = Mathf.Max(dt, 0.008f);
            GroundManeuver chosen = GroundPlanner.GetCachedActionForOffset(tickOffset);
            if (state.Dashing && chosen != GroundManeuver.Stand &&
                chosen != GroundManeuver.WalkLeft && chosen != GroundManeuver.WalkRight)
            {
                chosen = GroundManeuver.Stand;
            }

            _lastManeuver = chosen;
            LastAction = chosen.ToString() + "*";

            ApplyControls(
                state,
                chosen,
                dt,
                !_lastBestResult.AnyHit,
                tickOffset <= 1 && _lastBestResult.PlannedParryOnTick0,
                _lastBestResult.EndFallingOverDanger,
                _lastBestResult.MinHazardDist,
                false);
        }

        private static bool IsGroundPanicSuperArt(Super super)
        {
            return super == Super.level_super_invincible ||
                   super == Super.level_super_chalice_shield ||
                   super == Super.level_super_beam ||
                   super == Super.level_super_chalice_vert_beam ||
                   super == Super.level_super_ghost;
        }

        private static int FindStandingPlatformIndex(WorldState state, Vector2 pos)
        {
            if (!state.Grounded) return -1;
            int bestIdx = -1;
            float bestDy = float.MaxValue;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                if (pos.x >= p.Bounds.min.x - 25f && pos.x <= p.Bounds.max.x + 25f &&
                    pos.y <= p.Bounds.max.y + 15f && pos.y >= p.Bounds.min.y - 25f)
                {
                    float dy = Mathf.Abs(pos.y - p.Bounds.max.y);
                    if (dy < 45f && dy < bestDy)
                    {
                        bestDy = dy;
                        bestIdx = i;
                    }
                }
            }
            return bestIdx;
        }

        private static float GetLowestPlatformY(WorldState state)
        {
            if (state.Platforms.Count == 0) return -99999f;
            float min = float.MaxValue;
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                if (state.Platforms[i].Bounds.max.y < min)
                    min = state.Platforms[i].Bounds.max.y;
            }
            return min;
        }

        private static float ResolveParryDir(WorldState state, float parryCenterX, float playerCenterX, float fallbackAxisX)
        {
            float dx = parryCenterX - playerCenterX;
            if (Mathf.Abs(dx) > 8f)
                return Mathf.Sign(dx);
            if (Mathf.Abs(fallbackAxisX) > 0.1f)
                return Mathf.Sign(fallbackAxisX);

            float arenaMid = (state.ArenaLeft + state.ArenaRight) * 0.5f;
            return (state.PlayerPos.x >= arenaMid) ? -1f : 1f;
        }

        private static void ApplyControls(
            WorldState state, GroundManeuver man, float dt, bool noHit, bool plannedParry, bool fallingDanger, float minHazardDist, bool panicSuper)
        {
            float axisX = 0f;
            float axisY = 0f;
            bool jump = false;
            bool dash = false;

            if (man == GroundManeuver.WalkLeft || man == GroundManeuver.JumpShortLeft || man == GroundManeuver.JumpFullLeft)
                axisX = -1f;
            else if (man == GroundManeuver.WalkRight || man == GroundManeuver.JumpShortRight || man == GroundManeuver.JumpFullRight)
                axisX = 1f;

            if (man == GroundManeuver.DashLeft && !state.Dashing && !_wasDashPressed) { axisX = -1f; dash = true; }
            else if (man == GroundManeuver.DashRight && !state.Dashing && !_wasDashPressed) { axisX = 1f; dash = true; }
            else if (man == GroundManeuver.DuckDashLeft) { axisX = -0.6f; axisY = -1f; dash = !state.Dashing && !_wasDashPressed; }
            else if (man == GroundManeuver.DuckDashRight) { axisX = 0.6f; axisY = -1f; dash = !state.Dashing && !_wasDashPressed; }

            if (man == GroundManeuver.Duck)
            {
                axisY = -1f;
            }
            else if (man == GroundManeuver.DropPlatform)
            {
                axisY = -1f;
                jump = !_wasJumpPressed;
            }
            else if (GroundManeuvers.IsJump(man) && !state.Dashing)
            {
                bool isShort = (man == GroundManeuver.JumpShort || man == GroundManeuver.JumpShortLeft || man == GroundManeuver.JumpShortRight);
                if (state.Grounded || state.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                    jump = !_wasJumpPressed;
                else if (state.IsChalice && !state.ChaliceDoubleJumped && state.JumpState == LevelPlayerMotor.JumpManager.State.Used)
                    jump = !_wasJumpPressed;
                else if (state.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                    jump = isShort ? (state.JumpHoldTimer < 0.06f) : (state.JumpHoldTimer < JumpHoldMax - 0.001f);
            }
            else if (state.HasFloatCharm && !state.Grounded && state.VelYNorm > 0f && state.FloatTimer < 2f &&
                     state.JumpState == LevelPlayerMotor.JumpManager.State.Used)
            {
                jump = _wasJumpPressed;
            }

            bool canChaliceDashParry = state.IsChalice && !state.Dashing &&
                                       state.DashState == LevelPlayerMotor.DashManager.State.Ready &&
                                       (!state.Grounded || state.TimeSinceGroundDash > 0.1f) &&
                                       !_wasDashPressed;
            bool canAirJumpParry = !state.IsChalice && !state.Grounded && !state.Dashing &&
                                   state.JumpState != LevelPlayerMotor.JumpManager.State.Ready;

            if (state.Parryables.Count > 0 && (canAirJumpParry || canChaliceDashParry))
            {
                Vector2 pCenter = state.PlayerBounds.center;
                float gravMult = state.GravityReversed ? -1f : 1f;
                float vy = state.Grounded ? 0f : (-1620f * state.VelYNorm * gravMult);
                // Lead parry input by ~2 ticks vertically so the 0.2s parry circle hits before the hurtbox does
                Vector2 lookaheadCenter = pCenter + new Vector2(axisX * 490f * dt, Mathf.Clamp(vy * dt * 2.0f, -55f, 40f));

                float wallDist = Mathf.Min(state.PlayerPos.x - state.ArenaLeft, state.ArenaRight - state.PlayerPos.x);
                bool didParry = false;

                if (!BossHints.Current.DeferParrySwitches)
                {
                    for (int i = 0; i < state.Parryables.Count; i++)
                    {
                        var parry = state.Parryables[i];
                        if (!parry.IsParrySwitch) continue;

                        Vector2 switchHalf = new Vector2(46f, 46f);
                        if (plannedParry &&
                            (Vector2.Distance(pCenter, parry.Bounds.center) < 95f ||
                             CollisionMath.DistanceToEntity(pCenter, switchHalf, parry, parry.Bounds.center) <= 0f ||
                             CollisionMath.DistanceToEntity(lookaheadCenter, switchHalf, parry, parry.Bounds.center) <= 0f))
                        {
                            float parryDir = ResolveParryDir(state, parry.Bounds.center.x, pCenter.x, axisX);
                            if (state.IsChalice)
                            {
                                if (canChaliceDashParry) { dash = true; axisX = parryDir; didParry = true; }
                            }
                            else
                            {
                                jump = !_wasJumpPressed;
                                didParry = true;
                            }
                            if (didParry) break;
                        }
                    }
                }

                float minParryWall = Mathf.Max(135f, BossHints.Current.MinParryWallDist);
                bool allowWallParry = wallDist > minParryWall || state.FloorIsDangerous || (state.IsChessBoss && BossHints.Current.MinParryWallDist <= 0f);
                if (!didParry)
                {
                    Vector2 parryHalf = BossHints.Current.ChessParryFromAboveOnly ? new Vector2(36f, 62f) : new Vector2(46f, 46f);
                    Vector2 urgentHalf = new Vector2(38f, 38f);
                    for (int i = 0; i < state.Parryables.Count; i++)
                    {
                        var parry = state.Parryables[i];
                        if (parry.IsParrySwitch) continue;
                        if (BossHints.Current.ChessParryFromAboveOnly)
                        {
                            if (parry.Bounds.center.y > state.ArenaGround + 350f) continue;
                            // Press parry while hurtbox is above pawn top (0.2s parry window)
                            if (pCenter.y < parry.Bounds.center.y + parry.Bounds.extents.y + 4f) continue;
                        }
                        else if (state.IsChessBoss)
                        {
                            if (parry.Bounds.center.y > state.ArenaGround + 450f) continue;
                        }

                        // Always allow parrying an imminent/overlapping pink hazard even near walls
                        bool urgentOverlap = CollisionMath.DistanceToEntity(pCenter, urgentHalf, parry, parry.Bounds.center) <= 0f;
                        if (!allowWallParry && !urgentOverlap) continue;

                        // Do not prematurely cut a planned JumpHold short unless the pink hazard is about to hit us
                        if (!state.IsChalice && state.JumpState == LevelPlayerMotor.JumpManager.State.Hold &&
                            GroundManeuvers.IsJump(man) && !urgentOverlap && !plannedParry)
                        {
                            continue;
                        }

                        float parryDir = ResolveParryDir(state, parry.Bounds.center.x, pCenter.x, axisX);

                        bool inRange = urgentOverlap ||
                                       CollisionMath.DistanceToEntity(pCenter, parryHalf, parry, parry.Bounds.center) <= 0f ||
                                       (!BossHints.Current.ChessParryFromAboveOnly &&
                                        (CollisionMath.DistanceToEntity(lookaheadCenter, parryHalf, parry, parry.Bounds.center) <= 0f ||
                                         Vector2.Distance(pCenter, parry.Bounds.center) < 88f));

                        if (!inRange) continue;

                        if (plannedParry || urgentOverlap)
                        {
                            if (state.IsChalice)
                            {
                                if (canChaliceDashParry && (urgentOverlap || man == GroundManeuver.DashLeft || man == GroundManeuver.DashRight))
                                {
                                    dash = true;
                                    if (man != GroundManeuver.DashLeft && man != GroundManeuver.DashRight)
                                        axisX = parryDir;
                                }
                            }
                            else
                            {
                                jump = !_wasJumpPressed;
                            }
                            break;
                        }
                    }
                }
            }

            if (!state.MotorAllowInput)
            {
                jump = false;
                dash = false;
            }

            GroundCombat.DecideCombat(
                state, man, jump, dash, noHit, fallingDanger, minHazardDist, panicSuper, dt,
                ref axisX, ref axisY,
                out bool shoot, out bool lockAim, out bool super, out bool switchWeapon);

            if (!state.MotorAllowInput)
            {
                jump = false;
                dash = false;
                super = false;
            }

            // Edge-trigger Super and never press it while dashing / input-locked:
            // holding it through a dash caused the buffered press to expire before it could activate.
            bool superRequested = super && !state.Dashing && !dash && state.MotorAllowInput;
            super = superRequested && !_wasSuperPressed;
            _wasSuperPressed = superRequested;

            LastRawAxisX = axisX;
            LastRawAxisY = axisY;
            LastShootOut = shoot;
            LastSwitchOut = switchWeapon;

            if (state.ControlsReversed)
            {
                axisX = -axisX;
                if (man != GroundManeuver.DropPlatform)
                    axisY = -axisY;
            }

            if (state.CameraRotates)
                ApplyCameraRotation(ref axisX, ref axisY);

            _wasJumpPressed = jump;
            _wasDashPressed = dash;
            LastJumpOut = jump;
            LastDashOut = dash;
            LastLockOut = lockAim;
            LastSuperOut = super;

            BotInput.AxisX = axisX;
            BotInput.AxisY = axisY;
            BotInput.SetButton(CupheadButton.Shoot, shoot);
            BotInput.SetButton(CupheadButton.Jump, jump);
            BotInput.SetButton(CupheadButton.Dash, dash);
            BotInput.SetButton(CupheadButton.Lock, lockAim);
            BotInput.SetButton(CupheadButton.Super, super);
            BotInput.SetButton(CupheadButton.SwitchWeapon, switchWeapon);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyCameraRotation(ref float axisX, ref float axisY)
        {
            if (Level.Current != null && Level.Current.CameraRotates && Camera.main != null)
            {
                float rotZ = Camera.main.transform.rotation.eulerAngles.z;
                if (SettingsData.Data.rotateControlsWithCamera || Mathf.Abs(rotZ - 180f) <= 1f)
                {
                    Vector2 rotated = Quaternion.Inverse(Camera.main.transform.rotation) * new Vector2(axisX, axisY);
                    axisX = Mathf.Clamp(rotated.x, -1f, 1f);
                    axisY = Mathf.Clamp(rotated.y, -1f, 1f);
                }
            }
        }
    }
}