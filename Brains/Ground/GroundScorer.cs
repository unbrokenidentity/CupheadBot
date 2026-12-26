using System;
using UnityEngine;

namespace CupheadBot
{
    internal static partial class GroundScorer
    {
        internal struct ScoringContext
        {
            public bool SeekSwitchOverDanger;
            public Vector2 ParrySwitchPos;
            public bool HasAerial;
            public float IdealInterX;
            public float IdealGroundX;
            public bool OnDyingOrLastPlat;
            public float EndT;
            public bool HasNearestTarget;
            public Vector2 NearestTargetPos;
            public float IdealCenterX;
            public bool IsSpreadWeapon;
            public bool IsHomingWeapon;
            public float LowestPlatY;
        }

        private static bool[] _platDying = new bool[32];
        private static int _cachedPlatCount = 0;

        public static bool IsPlatformDyingCached(int platIdx)
        {
            return platIdx >= 0 && platIdx < _cachedPlatCount && _platDying[platIdx];
        }

        public static ScoringContext CreateContext(
            WorldState state,
            float dt,
            float arenaCenterX,
            float lowestPlatY,
            int startPlatIdx)
        {
            _cachedPlatCount = state.Platforms.Count;
            if (_cachedPlatCount > _platDying.Length)
                Array.Resize(ref _platDying, _cachedPlatCount);
            for (int i = 0; i < _cachedPlatCount; i++)
                _platDying[i] = BossHints.IsPlatformDying(state, i);

            bool hasActiveParrySwitch = TryFindNearestParrySwitch(state, out Vector2 parrySwitchPos);
            bool hasParrySwitch = hasActiveParrySwitch || BossHints.Current.HasPendingParrySwitch;
            if (!hasActiveParrySwitch && BossHints.Current.HasPendingParrySwitch)
                parrySwitchPos = BossHints.Current.PendingParrySwitchPos;

            bool seekSwitchOverDanger = hasParrySwitch && state.FloorIsDangerous;
            bool onDyingOrLastPlat = (startPlatIdx >= 0 && IsPlatformDyingCached(startPlatIdx)) ||
                                     (state.FloorIsDangerous && _cachedPlatCount <= 1);
            bool hasAerial = BossHints.Current.PreferLowPlatforms ||
                             (!BossHints.Current.PreferHighPlatforms && !state.FloorIsDangerous &&
                              HasAerialHazards(state, (_cachedPlatCount > 0) ? lowestPlatY : state.ArenaGround));

            float idealInterX = BossHints.Current.HasPreferredX
                ? BossHints.Current.PreferredX
                : Mathf.Clamp(arenaCenterX - 200f, state.ArenaLeft + 150f, state.ArenaRight - 150f);

            float idealGroundX = BossHints.Current.HasPreferredX
                ? BossHints.Current.PreferredX
                : Mathf.Clamp(arenaCenterX - 280f, state.ArenaLeft + 150f, state.ArenaRight - 150f);

            bool hasNearestTarget = state.Targets.Count > 0;
            Vector2 nearestTargetPos = hasNearestTarget ? (Vector2)FindNearestTarget(state).Bounds.center : Vector2.zero;

            Weapon weapon = state.CurrentWeapon;
            bool isSpreadWeapon = weapon == Weapon.level_weapon_spreadshot || weapon == Weapon.level_weapon_wide_shot;
            bool isHomingWeapon = weapon == Weapon.level_weapon_homing || weapon == Weapon.level_weapon_crackshot;
            float arenaCenter = (state.ArenaLeft + state.ArenaRight) * 0.5f;
            float idealCenterX = BossHints.Current.HasPreferredX
                ? BossHints.Current.PreferredX
                : Mathf.Clamp(arenaCenter - 180f, state.ArenaLeft + 150f, state.ArenaRight - 150f);

            if (BossHints.Current.ChessParryFromAboveOnly)
            {
                idealGroundX = arenaCenterX;
                idealInterX = arenaCenterX;
                if (state.Parryables.Count > 0 && TryFindNearestReachableParryable(state, out Vector2 chessParryPos))
                {
                    if (chessParryPos.y < state.ArenaGround + 165f)
                    {
                        idealGroundX = Mathf.Clamp(chessParryPos.x, state.ArenaLeft + 280f, state.ArenaRight - 280f);
                        idealInterX = idealGroundX;
                    }
                    else
                    {
                        float safeSide = (chessParryPos.x >= arenaCenterX) ? -220f : 220f;
                        idealGroundX = Mathf.Clamp(arenaCenterX + safeSide, state.ArenaLeft + 260f, state.ArenaRight - 260f);
                        idealInterX = idealGroundX;
                    }
                }
            }
            else if (state.IsChessBoss && !BossHints.Current.HasPreferredX)
            {
                idealGroundX = arenaCenterX;
                idealInterX = arenaCenterX;
            }
            else if (!BossHints.Current.HasPreferredX && hasNearestTarget)
            {
                float targetX = nearestTargetPos.x;
                if (targetX > arenaCenterX + 120f)
                    idealGroundX = Mathf.Clamp(targetX - 380f, state.ArenaLeft + 150f, state.ArenaRight - 150f);
                else if (targetX < arenaCenterX - 120f)
                    idealGroundX = Mathf.Clamp(targetX + 380f, state.ArenaLeft + 150f, state.ArenaRight - 150f);
            }

            return new ScoringContext
            {
                SeekSwitchOverDanger = seekSwitchOverDanger,
                ParrySwitchPos = parrySwitchPos,
                HasAerial = hasAerial,
                IdealInterX = idealInterX,
                IdealGroundX = idealGroundX,
                OnDyingOrLastPlat = onDyingOrLastPlat,
                EndT = GroundManeuvers.BeamHorizon * dt,
                HasNearestTarget = hasNearestTarget,
                NearestTargetPos = nearestTargetPos,
                IdealCenterX = idealCenterX,
                IsSpreadWeapon = isSpreadWeapon,
                IsHomingWeapon = isHomingWeapon,
                LowestPlatY = lowestPlatY
            };
        }

        private static bool TryFindNearestParrySwitch(WorldState state, out Vector2 pos)
        {
            pos = Vector2.zero;
            float bestDist = float.MaxValue;
            bool found = false;
            Vector2 p = state.PlayerBounds.center;

            for (int i = 0; i < state.Parryables.Count; i++)
            {
                if (!state.Parryables[i].IsParrySwitch) continue;
                Vector2 c = state.Parryables[i].Bounds.center;
                float d = (c - p).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    pos = c;
                    found = true;
                }
            }
            return found;
        }

        private static bool TryFindNearestReachableParryable(WorldState state, out Vector2 pos)
        {
            pos = Vector2.zero;
            float bestDist = float.MaxValue;
            bool found = false;
            Vector2 p = state.PlayerBounds.center;

            for (int i = 0; i < state.Parryables.Count; i++)
            {
                Vector2 c = state.Parryables[i].Bounds.center;
                if (c.y > state.ArenaGround + 350f) continue;
                float d = (c - p).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    pos = c;
                    found = true;
                }
            }
            return found;
        }

        private static bool HasAerialHazards(WorldState state, float baseFloorY)
        {
            for (int i = 0; i < state.Hazards.Count; i++)
            {
                if (state.Hazards[i].Bounds.center.y > baseFloorY + 60f)
                    return true;
            }
            return false;
        }

        public static TrackedEntity FindNearestTarget(WorldState state)
        {
            TrackedEntity best = state.Targets[0];
            float bestDist = float.MaxValue;
            Vector2 p = state.PlayerBounds.center;

            for (int i = 0; i < state.Targets.Count; i++)
            {
                float d = ((Vector2)state.Targets[i].Bounds.center - p).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = state.Targets[i];
                }
            }
            return best;
        }
    }
}