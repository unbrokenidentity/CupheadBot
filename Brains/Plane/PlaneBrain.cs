using System;
using UnityEngine;

namespace CupheadBot
{
    public static class PlaneBrain
    {
        private const int Step0Ticks = 14;
        private const int Step1Ticks = 22;
        private const int Horizon = Step0Ticks + Step1Ticks;
        private const int BeamWidth = 5;
        private const float SafetyPad = 10f;
        private const float ShrinkCooldownDuration = 0.23300001f;
        public const int MaxAltPaths = 4;

        private const float NormalSpeed = 520f;
        private const float ShrunkSpeed = 720f;
        private const float DiagonalScale = 0.75f;
        private const float EasingRate = 15f;

        private struct PlaneManeuver
        {
            public float AxisX;
            public float AxisY;
            public bool Shrink;
            public string Label;

            public PlaneManeuver(float x, float y, bool shrink, string label)
            {
                AxisX = x;
                AxisY = y;
                Shrink = shrink;
                Label = label;
            }
        }

        private struct PlaneSimState
        {
            public Vector2 Pos;
            public Vector2 TargetPos;
            public PlanePlayerAnimationController.ShrinkStates ShrinkState;
            public float ShrinkCooldown;
            public bool DashHeld;
            public int SmokeInvulnTicks;
            public int FirstHitTick;
            public int HitCount;
            public float MinHazardDist;
        }

        private struct PlaneBeamNode
        {
            public int RootIdx;
            public int Step1Idx;
            public PlaneSimState State;
            public float Score;
        }

        private static readonly PlaneManeuver[] _maneuvers =
        {
            new PlaneManeuver( 0f,  0f, false, "Hold"),
            new PlaneManeuver( 0f,  1f, false, "Up"),
            new PlaneManeuver( 0f, -1f, false, "Down"),
            new PlaneManeuver(-1f,  0f, false, "Left"),
            new PlaneManeuver( 1f,  0f, false, "Right"),
            new PlaneManeuver(-1f,  1f, false, "UpLeft"),
            new PlaneManeuver( 1f,  1f, false, "UpRight"),
            new PlaneManeuver(-1f, -1f, false, "DownLeft"),
            new PlaneManeuver( 1f, -1f, false, "DownRight"),
            new PlaneManeuver( 0f,  0f, true, "ShrinkHold"),
            new PlaneManeuver( 0f,  1f, true, "ShrinkUp"),
            new PlaneManeuver( 0f, -1f, true, "ShrinkDown"),
            new PlaneManeuver(-1f,  0f, true, "ShrinkLeft"),
            new PlaneManeuver( 1f,  0f, true, "ShrinkRight"),
            new PlaneManeuver(-1f,  1f, true, "ShrinkUpLeft"),
            new PlaneManeuver( 1f,  1f, true, "ShrinkUpRight"),
            new PlaneManeuver(-1f, -1f, true, "ShrinkDownLeft"),
            new PlaneManeuver( 1f, -1f, true, "ShrinkDownRight")
        };

        private static readonly PlaneBeamNode[] _rootNodes = new PlaneBeamNode[18];
        private static readonly PlaneBeamNode[] _beam = new PlaneBeamNode[BeamWidth];
        private static readonly PlaneBeamNode[] _bestPerBeam = new PlaneBeamNode[BeamWidth];

        public static readonly Vector2[] PredictedPath = new Vector2[Horizon];
        public static readonly Vector2[][] AltPaths = new Vector2[MaxAltPaths][];
        public static readonly bool[] AltPathHits = new bool[MaxAltPaths];
        public static int AltPathCount = 0;

        public static string LastAction = "None";
        public static float LastScore = 0f;
        public static readonly CandidateInfo[] LastCandidates = new CandidateInfo[5];
        public static int LastCandidateCount = 0;
        public static bool LastParryOut, LastShrinkOut, LastSuperOut;

        private static int _lastIdx = 0;
        private static bool _wasParryPressed = false;
        private static bool _wasShrinkPressed = false;

        static PlaneBrain()
        {
            for (int i = 0; i < MaxAltPaths; i++)
                AltPaths[i] = new Vector2[Horizon];
        }

        private static PlaneSimState CreateRootSimState(WorldState state)
        {
            return new PlaneSimState
            {
                Pos = state.PlayerPos,
                TargetPos = state.PlaneTargetPos,
                ShrinkState = state.PlaneShrinkState,
                ShrinkCooldown = state.PlaneShrinkCooldown,
                DashHeld = _wasShrinkPressed,
                SmokeInvulnTicks = (state.HasSmokeDash && state.PlaneShrinking) ? 3 : 0,
                FirstHitTick = 999,
                HitCount = 0,
                MinHazardDist = 9999f
            };
        }

        public static void Decide(WorldState state)
        {
            float dt = Mathf.Max(CupheadTime.FixedDelta, 0.008f);

            float idealX = BossHints.Current.HasPreferredX
                ? Mathf.Clamp(BossHints.Current.PreferredX, state.ArenaLeft + 90f, state.ArenaRight - 60f)
                : state.ArenaLeft + (state.ArenaRight - state.ArenaLeft) * 0.25f;

            if (BossHints.Current.HasSafeBounds)
                idealX = Mathf.Clamp(idealX, BossHints.Current.SafeLeft, BossHints.Current.SafeRight);

            float idealY = (state.ArenaGround + state.ArenaCeiling) * 0.5f;
            if (BossHints.Current.HasPendingParrySwitch && BossHints.Current.HasJumpTarget)
            {
                idealY = Mathf.Clamp(BossHints.Current.JumpTargetPos.y, state.ArenaGround + 60f, state.ArenaCeiling - 85f);
            }
            else if (state.Targets.Count > 0)
            {
                Vector2 target = FindBestTarget(state);
                idealY = Mathf.Clamp(target.y, state.ArenaGround + 80f, state.ArenaCeiling - 105f);
            }

            // Step 0: evaluate all 18 root maneuvers
            for (int i = 0; i < _maneuvers.Length; i++)
            {
                PlaneSimState s = CreateRootSimState(state);

                SimulateRange(state, _maneuvers[i], 0, Step0Ticks, dt, ref s, null);
                _rootNodes[i] = new PlaneBeamNode
                {
                    RootIdx = i,
                    Step1Idx = i,
                    State = s,
                    Score = ScorePlaneState(state, _maneuvers[i], in s, idealX, idealY)
                };
            }

            // Select top BeamWidth distinct root actions
            int beamCount = 0;
            bool[] used = new bool[_maneuvers.Length];
            for (int b = 0; b < BeamWidth; b++)
            {
                int bestR = -1;
                float bestRScore = float.NegativeInfinity;
                for (int i = 0; i < _maneuvers.Length; i++)
                {
                    if (used[i]) continue;
                    if (_rootNodes[i].Score > bestRScore)
                    {
                        bestRScore = _rootNodes[i].Score;
                        bestR = i;
                    }
                }
                if (bestR < 0) break;
                used[bestR] = true;
                _beam[beamCount++] = _rootNodes[bestR];
            }

            // Step 1: expand each root beam across non-shrink & shrink options
            PlaneBeamNode winner = _beam[0];
            float bestTotalScore = float.NegativeInfinity;
            LastCandidateCount = 0;

            for (int b = 0; b < beamCount; b++)
            {
                PlaneBeamNode parent = _beam[b];
                PlaneBeamNode bestChildForRoot = parent;
                float bestRootScore = float.NegativeInfinity;

                for (int j = 0; j < _maneuvers.Length; j++)
                {
                    PlaneSimState next = parent.State;
                    SimulateRange(state, _maneuvers[j], Step0Ticks, Horizon, dt, ref next, null);
                    float sc = ScorePlaneState(state, _maneuvers[parent.RootIdx], in next, idealX, idealY);
                    if (_maneuvers[j].Shrink)
                        sc -= (next.MinHazardDist > 75f) ? 90f : 15f;
                    if (parent.RootIdx == _lastIdx) sc += 45f;

                    if (sc > bestRootScore)
                    {
                        bestRootScore = sc;
                        bestChildForRoot = new PlaneBeamNode
                        {
                            RootIdx = parent.RootIdx,
                            Step1Idx = j,
                            State = next,
                            Score = sc
                        };
                    }
                }

                _bestPerBeam[b] = bestChildForRoot;

                if (LastCandidateCount < LastCandidates.Length)
                {
                    LastCandidates[LastCandidateCount++] = new CandidateInfo
                    {
                        Name = _maneuvers[bestChildForRoot.RootIdx].Label,
                        Score = bestChildForRoot.Score,
                        AnyHit = bestChildForRoot.State.FirstHitTick < 999,
                        HitTick = bestChildForRoot.State.FirstHitTick,
                        MinDist = bestChildForRoot.State.MinHazardDist
                    };
                }

                if (bestChildForRoot.Score > bestTotalScore)
                {
                    bestTotalScore = bestChildForRoot.Score;
                    winner = bestChildForRoot;
                }
            }

            // Replay winning trajectory and top alternatives for DebugOverlay
            ReplayPlaneNode(state, winner, dt, PredictedPath);
            AltPathCount = 0;
            if (DebugOverlay.Enabled)
            {
                for (int b = 0; b < beamCount && AltPathCount < MaxAltPaths; b++)
                {
                    if (_bestPerBeam[b].RootIdx == winner.RootIdx) continue;
                    ReplayPlaneNode(state, _bestPerBeam[b], dt, AltPaths[AltPathCount]);
                    AltPathHits[AltPathCount] = _bestPerBeam[b].State.FirstHitTick < 999;
                    AltPathCount++;
                }
            }

            _lastIdx = winner.RootIdx;
            var chosen = _maneuvers[winner.RootIdx];
            LastAction = chosen.Label;
            LastScore = bestTotalScore;

            bool bestSafe = winner.State.FirstHitTick >= 999;
            float bestMinDist = winner.State.MinHazardDist;

            bool parry = false;
            if (state.Parryables.Count > 0 && bestSafe)
            {
                Vector2 pCenter = state.PlayerBounds.center;
                for (int i = 0; i < state.Parryables.Count; i++)
                {
                    var pEnt = state.Parryables[i];
                    if (pEnt.IsParrySwitch && BossHints.Current.HasPendingParrySwitch &&
                        Vector2.Distance(pEnt.Bounds.center, BossHints.Current.PendingParrySwitchPos) > 65f)
                    {
                        continue;
                    }

                    if (Vector2.Distance(pCenter, pEnt.Bounds.center) < 90f &&
                        IsPlaneParrySafe(state, pEnt.RootInstanceId))
                    {
                        parry = !_wasParryPressed;
                        break;
                    }
                }
            }
            _wasParryPressed = parry;

            bool fireSuper = bestSafe && bestMinDist > 130f && state.SuperMeter >= 10f &&
                             state.Targets.Count > 0 && !chosen.Shrink;

            // Release Dash while in cooldown or busy so GetButtonDown fires on the exact tick ShrinkState becomes Ready
            bool shrinkOut = chosen.Shrink &&
                             state.PlaneShrinkState != PlanePlayerAnimationController.ShrinkStates.Cooldown &&
                             !state.PlaneParrying && !state.PlaneWeaponBusy;
            _wasShrinkPressed = shrinkOut;

            LastParryOut = parry;
            LastShrinkOut = shrinkOut;
            LastSuperOut = fireSuper;

            BotInput.AxisX = state.ControlsReversed ? -chosen.AxisX : chosen.AxisX;
            BotInput.AxisY = state.ControlsReversed ? -chosen.AxisY : chosen.AxisY;
            BotInput.SetButton(CupheadButton.Dash, shrinkOut);
            BotInput.SetButton(CupheadButton.Shoot, true);
            BotInput.SetButton(CupheadButton.Jump, parry);
            BotInput.SetButton(CupheadButton.Super, fireSuper);
            BotInput.SetButton(CupheadButton.Lock, false);
        }

        private static void ReplayPlaneNode(WorldState state, in PlaneBeamNode node, float dt, Vector2[] pathOut)
        {
            PlaneSimState replay = CreateRootSimState(state);
            SimulateRange(state, _maneuvers[node.RootIdx], 0, Step0Ticks, dt, ref replay, pathOut);
            SimulateRange(state, _maneuvers[node.Step1Idx], Step0Ticks, Horizon, dt, ref replay, pathOut);
        }

        private static bool IsPlaneParrySafe(WorldState state, int ignoreRootId)
        {
            Vector2 pCenter = state.PlayerBounds.center;
            Vector2 boxHalf = new Vector2(40f, 40f);
            for (int h = 0; h < state.Hazards.Count; h++)
            {
                var haz = state.Hazards[h];
                if (haz.RootInstanceId == ignoreRootId) continue;
                Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)haz.Bounds.center;
                if (CollisionMath.DistanceToEntity(pCenter, boxHalf, haz, baseCenter) < 35f)
                    return false;
            }
            return true;
        }

        private static Vector2 FindBestTarget(WorldState state)
        {
            Vector2 p = state.PlayerBounds.center;
            Vector2 best = state.Targets[0].Bounds.center;
            float bestDist = float.MaxValue;

            for (int i = 0; i < state.Targets.Count; i++)
            {
                Vector2 tc = state.Targets[i].Bounds.center;
                float d = (tc - p).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = tc;
                }
            }
            return best;
        }

        private static void SimulateRange(
            WorldState state,
            PlaneManeuver man,
            int startTick,
            int endTick,
            float dt,
            ref PlaneSimState s,
            Vector2[] pathOut)
        {
            Vector2 boxOffset = new Vector2(-10f, 20f);

            for (int t = startTick; t < endTick; t++)
            {
                // Mirror PlanePlayerAnimationController.HandleShrunk cooldown and edge-triggered Shrink_In
                if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Cooldown)
                {
                    if (s.ShrinkCooldown <= 0f)
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Ready;
                    s.ShrinkCooldown -= dt;
                }

                bool blockedByAction = (t < 2) && (state.PlaneParrying || state.PlaneWeaponBusy);
                bool wantShrink = man.Shrink;

                if (!blockedByAction && s.ShrinkState != PlanePlayerAnimationController.ShrinkStates.Cooldown)
                {
                    if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Ready && wantShrink && !s.DashHeld)
                    {
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Shrunk;
                        if (state.HasSmokeDash)
                            s.SmokeInvulnTicks = 5;
                    }
                    else if (s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk && !wantShrink)
                    {
                        s.ShrinkState = PlanePlayerAnimationController.ShrinkStates.Cooldown;
                        s.ShrinkCooldown = ShrinkCooldownDuration;
                        s.SmokeInvulnTicks = 0;
                    }
                }

                bool isShrunkNow = s.ShrinkState == PlanePlayerAnimationController.ShrinkStates.Shrunk;
                s.DashHeld = wantShrink && isShrunkNow;

                bool smokeInvuln = s.SmokeInvulnTicks > 0;
                if (s.SmokeInvulnTicks > 0) s.SmokeInvulnTicks--;

                float speed = isShrunkNow ? ShrunkSpeed : NormalSpeed;
                if (man.AxisX != 0f && man.AxisY != 0f)
                    speed *= DiagonalScale;

                s.TargetPos.x = Mathf.Clamp(s.TargetPos.x + man.AxisX * speed * dt, state.ArenaLeft + 70f, state.ArenaRight - 30f);
                s.TargetPos.y = Mathf.Clamp(s.TargetPos.y + man.AxisY * speed * dt, state.ArenaGround + 35f, state.ArenaCeiling - 65f);
                s.Pos = Vector2.Lerp(s.Pos, s.TargetPos, EasingRate * dt);
                if (pathOut != null) pathOut[t] = s.Pos;

                if (smokeInvuln) continue;
                if (state.IsPostHitInvuln && t < 12) continue;

                Vector2 boxHalf = isShrunkNow
                    ? new Vector2(22.5f + SafetyPad, 22.5f + SafetyPad)
                    : new Vector2(37.5f + SafetyPad, 37.5f + SafetyPad);
                Vector2 pCenter = s.Pos + boxOffset;
                float futureT = (t + 1) * dt;

                for (int h = 0; h < state.Hazards.Count; h++)
                {
                    var haz = state.Hazards[h];
                    Vector2 hCenter;
                    if (haz.IsOrbiting)
                    {
                        float angle = haz.OrbitAngleRad + haz.OrbitOmegaRad * futureT;
                        hCenter = haz.OrbitRootPos + haz.OrbitRootVel * futureT
                                + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * haz.OrbitRadius;
                    }
                    else
                    {
                        bool isLargeBossPart = !haz.IsExactProjectile && haz.Bounds.size.y >= 180f && haz.Velocity.sqrMagnitude < 900f * 900f;
                        float velT = isLargeBossPart ? Mathf.Min(futureT, 0.22f) : futureT;
                        float accT = haz.IsExactProjectile ? futureT : (isLargeBossPart ? Mathf.Min(futureT, 0.12f) : Mathf.Min(futureT, 0.22f));
                        Vector2 baseCenter = haz.IsObb ? haz.ObbCenter : (Vector2)haz.Bounds.center;
                        hCenter = baseCenter + haz.Velocity * velT + 0.5f * haz.Acceleration * (accT * accT);
                    }

                    float dist = CollisionMath.DistanceToEntity(pCenter, boxHalf, haz, hCenter);
                    if (dist < s.MinHazardDist) s.MinHazardDist = dist;

                    if (dist <= 0f)
                    {
                        if (t < s.FirstHitTick) s.FirstHitTick = t;
                        s.HitCount++;
                    }
                }
            }
        }

        private static float ScorePlaneState(
            WorldState state,
            PlaneManeuver rootMan,
            in PlaneSimState s,
            float idealX,
            float idealY)
        {
            bool anyHit = s.FirstHitTick < 999;
            float score = anyHit
                ? (-100000f + s.FirstHitTick * 1000f - s.HitCount * 150f)
                : 100000f;

            score += Mathf.Clamp(s.MinHazardDist, 0f, 100f) * 1.8f;
            score -= Mathf.Abs(s.Pos.x - idealX) * 0.45f;
            score -= Mathf.Abs(s.Pos.y - idealY) * 0.55f;

            // Penalize getting pinned in corners or against the screen edges where dodging room disappears
            float leftDist = s.Pos.x - (state.ArenaLeft + 70f);
            if (leftDist < 90f) score -= (90f - leftDist) * 8.0f;

            float ceilDist = (state.ArenaCeiling - 65f) - s.Pos.y;
            if (ceilDist < 55f) score -= (55f - ceilDist) * 7.0f;

            float groundDist = s.Pos.y - (state.ArenaGround + 35f);
            if (groundDist < 55f) score -= (55f - groundDist) * 7.0f;

            if (BossHints.Current.HasSafeBounds &&
                (s.Pos.x < BossHints.Current.SafeLeft || s.Pos.x > BossHints.Current.SafeRight))
            {
                score -= 3000f;
            }

            if (BossHints.Current.IsXInAvoidColumn(s.Pos.x))
            {
                score -= 1200f;
            }

            // Apply a gradient inside AvoidPlaneY bands so the planner actively exits toward clear space
            int avoidYCount = BossHints.Current.AvoidPlaneYCount;
            for (int i = 0; i < avoidYCount; i++)
            {
                if (!BossHints.Current.GetAvoidPlaneY(i, out float ay, out float ahh)) continue;
                float dy = Mathf.Abs((s.Pos.y + 20f) - ay);
                if (dy < ahh)
                    score -= 900f + (ahh - dy) * 8.0f;
            }

            // Avoid dropping shrink right next to hazards, which triggers a 0.233s unshrunk cooldown
            if (rootMan.Shrink)
            {
                if (s.MinHazardDist > 75f) score -= 180f;
                else if (!state.PlaneShrunk) score -= 35f;
            }

            return score;
        }
    }
}