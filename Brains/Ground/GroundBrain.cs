using UnityEngine;

namespace CupheadBot
{
    public static class GroundBrain
    {
        private const float JumpHoldMax = 0.16f;
        public const int MaxAltPaths = 4;

        public static readonly Vector2[] PredictedPath = new Vector2[GroundManeuvers.Horizon];
        public static readonly Vector2[][] AltPaths = new Vector2[MaxAltPaths][];
        public static readonly bool[] AltPathHits = new bool[MaxAltPaths];
        public static int AltPathCount = 0;

        public static string LastAction = "None";
        public static float LastScore = 0f;
        public static bool LastAnyGroundSafe = false;
        public static readonly CandidateInfo[] LastCandidates = new CandidateInfo[5];
        public static int LastCandidateCount = 0;
        public static bool LastJumpOut, LastDashOut, LastLockOut, LastSuperOut;

        private static GroundManeuver _lastManeuver = GroundManeuver.Stand;
        private static bool _wasJumpPressed = false;
        private static bool _wasDashPressed = false;

        static GroundBrain()
        {
            for (int i = 0; i < MaxAltPaths; i++)
                AltPaths[i] = new Vector2[GroundManeuvers.Horizon];
        }

        public static void Decide(WorldState state)
        {
            float dt = Mathf.Max(CupheadTime.FixedDelta, 0.008f);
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
            LastAnyGroundSafe = anyGroundSafe;

            ApplyControls(
                state,
                chosen,
                dt,
                !bestResult.AnyHit,
                bestResult.TouchedParry,
                bestResult.EndFallingOverDanger,
                bestResult.MinHazardDist);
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

        private static bool IsParryBounceSafe(WorldState state, float axisX, float dt, int ignoreRootId, out float minOtherDist)
        {
            minOtherDist = 9999f;
            Vector2 pos = state.PlayerPos;
            float gravMult = state.GravityReversed ? -1f : 1f;
            float velYNorm = -1f;
            float deltaVy = (1620f / (7.3f * 60f)) * dt;
            Vector2 boxOffset = new Vector2(0f, 50f * gravMult);
            Vector2 boxHalf = state.IsChessBoss ? new Vector2(30f, 32f) : new Vector2(28f, 28f);

            for (int t = 1; t <= 22; t++)
            {
                velYNorm = Mathf.Clamp(velYNorm + deltaVy, -10f, 1f);
                float vx = axisX * 490f;
                float vy = -1620f * velYNorm * gravMult;
                pos.x = Mathf.Clamp(pos.x + vx * dt, state.ArenaLeft + 26f, state.ArenaRight - 26f);
                pos.y += vy * dt;

                Vector2 pCenter = pos + boxOffset;
                float nextT = t * dt;

                for (int h = 0; h < state.Hazards.Count; h++)
                {
                    var haz = state.Hazards[h];
                    if (haz.RootInstanceId == ignoreRootId) continue;

                    bool isLargeBossPart = !haz.IsExactProjectile && haz.Bounds.size.y >= 180f && haz.Velocity.sqrMagnitude < 900f * 900f;
                    float velT = isLargeBossPart ? Mathf.Min(nextT, 0.22f) : nextT;
                    float accT = haz.IsExactProjectile ? nextT : (isLargeBossPart ? Mathf.Min(nextT, 0.12f) : Mathf.Min(nextT, 0.20f));

                    Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)haz.Bounds.center;
                    Vector2 hCenter = baseCenter + haz.Velocity * velT + 0.5f * haz.Acceleration * (accT * accT);

                    if (state.HasSolidFloor && !state.FloorIsDangerous &&
                        (haz.Acceleration.y < -200f || (!haz.IsExactProjectile && haz.Velocity.y < -250f)) &&
                        baseCenter.y >= state.ArenaGround)
                    {
                        float minGroundY = state.ArenaGround + haz.Bounds.extents.y;
                        if (hCenter.y < minGroundY) hCenter.y = minGroundY;
                    }

                    float dist = CollisionMath.DistanceToEntity(pCenter, boxHalf, haz, hCenter);
                    if (dist < minOtherDist) minOtherDist = dist;
                    if (dist <= 0f)
                        return false;
                }
            }
            return true;
        }

        private static bool IsAnyParryBounceSafe(WorldState state, float parryDir, float dt, int ignoreRootId, out float minOtherDist)
        {
            if (IsParryBounceSafe(state, parryDir, dt, ignoreRootId, out minOtherDist))
                return true;
            if (IsParryBounceSafe(state, 0f, dt, ignoreRootId, out minOtherDist))
                return true;
            return IsParryBounceSafe(state, -parryDir, dt, ignoreRootId, out minOtherDist);
        }

        private static void ApplyControls(
            WorldState state, GroundManeuver man, float dt, bool noHit, bool plannedParry, bool fallingDanger, float minHazardDist)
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

            if (man == GroundManeuver.Duck)
            {
                axisY = -1f;
            }
            else if (man == GroundManeuver.DropPlatform)
            {
                axisY = -1f;
                jump = true;
            }
            else if (GroundManeuvers.IsJump(man))
            {
                bool isShort = (man == GroundManeuver.JumpShort || man == GroundManeuver.JumpShortLeft || man == GroundManeuver.JumpShortRight);
                if (state.Grounded || state.JumpState == LevelPlayerMotor.JumpManager.State.Ready)
                    jump = true;
                else if (state.IsChalice && !state.ChaliceDoubleJumped && state.JumpState == LevelPlayerMotor.JumpManager.State.Used)
                    jump = !_wasJumpPressed;
                else if (state.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
                    jump = isShort ? (state.JumpHoldTimer < 0.045f) : (state.JumpHoldTimer < JumpHoldMax - 0.01f);
            }
            else if (state.HasFloatCharm && !state.Grounded && state.VelYNorm > 0f && state.FloatTimer < 2f &&
                     state.JumpState == LevelPlayerMotor.JumpManager.State.Used)
            {
                jump = _wasJumpPressed;
            }

            bool canChaliceDashParry = state.IsChalice && !state.Dashing &&
                                       state.DashState == LevelPlayerMotor.DashManager.State.Ready && !_wasDashPressed;

            if (state.Parryables.Count > 0 && ((!state.Grounded && !state.Dashing) || canChaliceDashParry))
            {
                Vector2 pCenter = state.PlayerBounds.center;
                float gravMult = state.GravityReversed ? -1f : 1f;
                float vy = state.Grounded ? 0f : (-1620f * state.VelYNorm * gravMult);
                // Lead parry input by ~2 ticks vertically so the 0.2s parry circle hits before the hurtbox does
                Vector2 lookaheadCenter = pCenter + new Vector2(axisX * 490f * dt, Mathf.Clamp(vy * dt * 2.0f, -55f, 40f));

                float wallDist = Mathf.Min(state.PlayerPos.x - state.ArenaLeft, state.ArenaRight - state.PlayerPos.x);
                bool didParry = false;

                for (int i = 0; i < state.Parryables.Count; i++)
                {
                    var parry = state.Parryables[i];
                    if (!parry.IsParrySwitch) continue;
                    if (BossHints.Current.DeferParrySwitches && !state.FloorIsDangerous) continue;

                    Vector2 switchHalf = new Vector2(46f, 46f);
                    if (Vector2.Distance(pCenter, parry.Bounds.center) < 95f ||
                        CollisionMath.DistanceToEntity(pCenter, switchHalf, parry, parry.Bounds.center) <= 0f ||
                        CollisionMath.DistanceToEntity(lookaheadCenter, switchHalf, parry, parry.Bounds.center) <= 0f)
                    {
                        float parryDir = (Mathf.Abs(parry.Bounds.center.x - pCenter.x) > 8f)
                            ? Mathf.Sign(parry.Bounds.center.x - pCenter.x)
                            : axisX;
                        if (state.FloorIsDangerous || (noHit && IsParryBounceSafe(state, parryDir, dt, parry.RootInstanceId, out _)))
                        {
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
                if (!didParry && !fallingDanger && (wallDist > minParryWall || state.FloorIsDangerous || (state.IsChessBoss && BossHints.Current.MinParryWallDist <= 0f)))
                {
                    Vector2 parryHalf = BossHints.Current.ChessParryFromAboveOnly ? new Vector2(36f, 62f) : new Vector2(46f, 46f);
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

                        float parryDir = (Mathf.Abs(parry.Bounds.center.x - pCenter.x) > 8f)
                            ? Mathf.Sign(parry.Bounds.center.x - pCenter.x)
                            : axisX;

                        bool inRange = CollisionMath.DistanceToEntity(pCenter, parryHalf, parry, parry.Bounds.center) <= 0f ||
                                       (!BossHints.Current.ChessParryFromAboveOnly &&
                                        (CollisionMath.DistanceToEntity(lookaheadCenter, parryHalf, parry, parry.Bounds.center) <= 0f ||
                                         Vector2.Distance(pCenter, parry.Bounds.center) < 88f));

                        bool bounceSafe = (plannedParry && noHit) ||
                                          IsAnyParryBounceSafe(state, parryDir, dt, parry.RootInstanceId, out float minOtherDist) &&
                                          (BossHints.Current.ChessParryFromAboveOnly || minOtherDist > 25f);

                        if (inRange && (bounceSafe || !noHit))
                        {
                            if (state.IsChalice)
                            {
                                if (canChaliceDashParry) { dash = true; axisX = parryDir; }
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

            GroundCombat.DecideCombat(
                state, man, jump, dash, noHit, fallingDanger, minHazardDist,
                ref axisX, ref axisY,
                out bool shoot, out bool lockAim, out bool super, out bool switchWeapon);

            if (state.ControlsReversed)
            {
                axisX = -axisX;
                axisY = -axisY;
            }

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
    }
}