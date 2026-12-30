using UnityEngine;

namespace CupheadBot
{
    internal static class GroundCombat
    {
        private static int _chargeTicks = 0;
        private static int _releaseTicks = 0;
        private static int _switchCooldown = 0;
        private static bool _wasSwitchPressed = false;

        public static int CurrentChargeTicks => _chargeTicks;

        public static void ResetState()
        {
            _chargeTicks = 0;
            _releaseTicks = 0;
            _switchCooldown = 0;
            _wasSwitchPressed = false;
        }

        public static void DecideCombat(
            WorldState state,
            GroundManeuver man,
            bool jump,
            bool dash,
            bool noHit,
            bool fallingDanger,
            float minHazardDist,
            bool panicSuper,
            float dt,
            ref float axisX,
            ref float axisY,
            out bool shoot,
            out bool lockAim,
            out bool super,
            out bool switchWeapon)
        {
            shoot = !BossHints.Current.HoldFire;
            lockAim = false;
            super = panicSuper;
            switchWeapon = false;

            if (_switchCooldown > 0) _switchCooldown--;

            if (BossHints.Current.HoldFire || state.IsChessBoss || state.Targets.Count == 0)
            {
                _chargeTicks = 0;
                _releaseTicks = 0;
                _wasSwitchPressed = false;
                return;
            }

            Vector2 targetPos = GroundScorer.FindNearestTarget(state).Bounds.center;
            Vector2 d = targetPos - (Vector2)state.PlayerBounds.center;
            float distToTarget = d.magnitude;

            // Aiming (never alter horizontal movement when dashing or jumping)
            if (man != GroundManeuver.Duck && man != GroundManeuver.DropPlatform && !dash && !state.Dashing)
            {
                if (man == GroundManeuver.Stand && state.Grounded && !jump)
                {
                    bool onFallThroughPlat = false;
                    for (int i = 0; i < state.Platforms.Count; i++)
                    {
                        var p = state.Platforms[i];
                        if (p.CanFallThrough &&
                            state.PlayerPos.x >= p.Bounds.min.x - 25f && state.PlayerPos.x <= p.Bounds.max.x + 25f &&
                            Mathf.Abs(state.PlayerPos.y - p.Bounds.max.y) < 35f)
                        {
                            onFallThroughPlat = true;
                            break;
                        }
                    }
                    bool blockDownAimOnPlat = onFallThroughPlat && (state.FloorIsDangerous || state.MotorBufferedInputId >= 0);

                    bool skipLock = state.IsChalice && minHazardDist < 170f;
                    if (!skipLock)
                    {
                        lockAim = true;
                        axisX = (Mathf.Abs(d.x) > 55f) ? Mathf.Sign(d.x) : 0f;
                        if (d.y > Mathf.Abs(d.x) * 0.42f) axisY = 1f;
                        else if (d.y < -Mathf.Abs(d.x) * 0.42f && !blockDownAimOnPlat) axisY = -1f;
                        if (axisX == 0f && axisY == 0f) axisX = 1f;
                    }
                    else if (d.y > Mathf.Abs(d.x) * 0.45f)
                    {
                        axisY = 1f;
                    }
                }
                else
                {
                    if (d.y > Mathf.Abs(d.x) * 0.45f) axisY = 1f;
                    else if (!state.Grounded && d.y < -Mathf.Abs(d.x) * 0.45f) axisY = -1f;
                }
            }

            bool aligned = Mathf.Abs(d.y) < 90f || Mathf.Abs(d.x) < 90f || Mathf.Abs(Mathf.Abs(d.x) - Mathf.Abs(d.y)) < 90f;

            // Charge weapon handling (Cuphead resets and fires charge when dashing)
            if (state.CurrentWeapon == Weapon.level_weapon_charge && !dash && !state.Dashing)
            {
                if (_releaseTicks > 0)
                {
                    shoot = false;
                    _releaseTicks--;
                    _chargeTicks = 0;
                }
                else
                {
                    _chargeTicks++;
                    if (_chargeTicks >= 64 && aligned)
                    {
                        shoot = false;
                        _releaseTicks = 2;
                    }
                }
            }
            else
            {
                _chargeTicks = 0;
                _releaseTicks = 0;
            }

            // Smart weapon switching
            if (_switchCooldown <= 0 && !_wasSwitchPressed &&
                state.SecondaryWeapon != Weapon.None &&
                state.EquippedCharm != Charm.charm_curse &&
                !dash && !state.Dashing)
            {
                Weapon other = (state.CurrentWeapon == state.PrimaryWeapon) ? state.SecondaryWeapon : state.PrimaryWeapon;
                bool targetOutsideSafe = BossHints.Current.HasSafeBounds &&
                    (targetPos.x < BossHints.Current.SafeLeft - 40f || targetPos.x > BossHints.Current.SafeRight + 40f);
                int curScore = ScoreWeaponForDistance(state.CurrentWeapon, distToTarget, targetOutsideSafe);
                int otherScore = ScoreWeaponForDistance(other, distToTarget, targetOutsideSafe);
                if (otherScore >= curScore + 2)
                {
                    switchWeapon = true;
                    _switchCooldown = 45;
                }
            }
            _wasSwitchPressed = switchWeapon;

            // Super Art vs EX (only fire when safe, grounded, and enough margin for EX knockback)
            bool safe = noHit && !fallingDanger && !dash && !state.Dashing;
            if (safe && state.Grounded && !jump)
            {
                bool hasSuperArt = state.EquippedSuper != Super.None &&
                                   state.EquippedCharm != Charm.charm_EX &&
                                   !state.ChaliceShieldOn;
                bool canSuperHere = !state.FloorIsDangerous ||
                                    state.EquippedSuper == Super.level_super_invincible ||
                                    state.EquippedSuper == Super.level_super_chalice_shield ||
                                    IsOnStationarySafePlatform(state);
                bool canExHere = !state.FloorIsDangerous || !BossHints.Current.FloorTouchIsHazard;

                bool isInvulnSuper = state.EquippedSuper == Super.level_super_invincible ||
                                     state.EquippedSuper == Super.level_super_chalice_shield;
                float minSuperHazardDist = isInvulnSuper ? 110f : 220f;
                if (hasSuperArt && canSuperHere && state.SuperMeter >= 50f && minHazardDist > minSuperHazardDist &&
                    (aligned || isInvulnSuper))
                {
                    super = true;
                }
                else if (canExHere && state.SuperMeter >= 10f && aligned &&
                         (!hasSuperArt || (state.BossRemainingHP > 0f && state.BossRemainingHP < 120f)) &&
                         IsExSafeSimulation(state, axisX, axisY, dt))
                {
                    super = true;
                }
            }
        }

        private static bool IsOnStationarySafePlatform(WorldState state)
        {
            for (int i = 0; i < state.Platforms.Count; i++)
            {
                var p = state.Platforms[i];
                if (state.PlayerPos.x >= p.Bounds.min.x + 25f && state.PlayerPos.x <= p.Bounds.max.x - 25f &&
                    Mathf.Abs(state.PlayerPos.y - p.Bounds.max.y) < 30f)
                {
                    return Mathf.Abs(p.Velocity.x) < 20f &&
                           Mathf.Abs(p.Velocity.y) < 20f &&
                           !BossHints.IsPlatformDying(state, i);
                }
            }
            return false;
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

        private static bool IsExSafeSimulation(WorldState state, float aimDirX, float aimDirY, float dt)
        {
            const int ticks = 26;

            float vx = 0f;
            if (Mathf.Abs(aimDirY) < 0.9f)
            {
                float dirX = (Mathf.Abs(aimDirX) > 0.1f) ? Mathf.Sign(aimDirX) : (state.FacingDir != 0f ? state.FacingDir : 1f);
                vx = -dirX * 230f;
            }

            float gravMult = state.GravityReversed ? -1f : 1f;
            Vector2 pos = state.PlayerPos;
            float minClampX = Mathf.Min(state.LevelLeft + 25f, state.PlayerPos.x);
            float maxClampX = Mathf.Max(state.LevelRight - 25f, state.PlayerPos.x);
            float halfX = 31f;
            float halfY = 58.5f;

            bool floorSafe = state.HasSolidFloor &&
                (!state.FloorIsDangerous ||
                 (!BossHints.Current.FloorTouchIsHazard && state.Platforms.Count > 0 &&
                  (state.PitY <= -90000f || state.ArenaGround > state.PitY + 20f)));

            int hazCount = SimFrameCache.HazardCount;
            int platCount = SimFrameCache.PlatCount;
            int standPlatIdx = FindStandingPlatformIndex(state, state.PlayerPos);
            bool trackStandPlat = standPlatIdx >= 0 && standPlatIdx < platCount;

            for (int t = 0; t < ticks; t++)
            {
                int ft = Mathf.Clamp(t, 0, GroundManeuvers.TotalHorizon - 1);

                if (trackStandPlat && !BossHints.IsPlatformDying(state, standPlatIdx))
                {
                    BakedPlatformFrame currentStandPlat = SimFrameCache.PlatFrames[ft * platCount + standPlatIdx];
                    if (currentStandPlat.Active)
                        pos.x += currentStandPlat.VelX * dt;
                }

                pos.x = Mathf.Clamp(pos.x + vx * dt, minClampX, maxClampX);

                if (BossHints.Current.HasSafeBounds &&
                    (pos.x < BossHints.Current.SafeLeft || pos.x > BossHints.Current.SafeRight))
                    return false;
                if (BossHints.Current.IsXInAvoidColumn(pos.x, 10f))
                    return false;

                float pCenterX = pos.x;
                float pCenterY = pos.y + 62f * gravMult;

                if (state.PitY > -90000f && pos.y <= state.PitY)
                    return false;

                int baseIdx = ft * hazCount;
                for (int h = 0; h < hazCount; h++)
                {
                    BakedHazard bh = SimFrameCache.Hazards[baseIdx + h];
                    if (ft < bh.ActiveFromTick || ft >= bh.ActiveUntilTick) continue;
                    float dist = GroundCollisionSim.BakedHazardDistance(in bh, pCenterX, pCenterY, halfX, halfY);
                    if (dist <= 10f)
                        return false;
                }

                if (!floorSafe)
                {
                    bool supported = false;
                    if (platCount > 0)
                    {
                        int platBase = ft * platCount;
                        if (trackStandPlat)
                        {
                            BakedPlatformFrame standPlat = SimFrameCache.PlatFrames[platBase + standPlatIdx];
                            if (!standPlat.Active ||
                                pos.x < standPlat.MinX - 24.5f || pos.x > standPlat.MaxX + 24.5f)
                            {
                                return false;
                            }
                            supported = true;
                        }
                        else
                        {
                            for (int p = 0; p < platCount; p++)
                            {
                                BakedPlatformFrame plat = SimFrameCache.PlatFrames[platBase + p];
                                if (!plat.Active) continue;
                                if (pos.x >= plat.MinX - 24.5f && pos.x <= plat.MaxX + 24.5f &&
                                    pos.y >= plat.TopY - 60f && pos.y <= plat.TopY + 20f)
                                {
                                    supported = true;
                                    break;
                                }
                            }
                        }
                    }
                    if (!supported)
                        return false;
                }
            }

            return true;
        }

        private static int ScoreWeaponForDistance(Weapon w, float dist, bool targetOutsideSafe)
        {
            switch (w)
            {
                case Weapon.level_weapon_spreadshot:
                case Weapon.level_weapon_wide_shot:
                    // Do not swap to close-range spread when it would drag us out of the safe zone.
                    return (dist < 340f && !targetOutsideSafe) ? 5 : 1;
                case Weapon.level_weapon_homing:
                case Weapon.level_weapon_crackshot:
                    return (dist > 450f || targetOutsideSafe) ? 5 : 2;
                case Weapon.level_weapon_charge:
                    return (dist >= 250f && dist <= 700f) ? 4 : 2;
                case Weapon.level_weapon_peashot:
                case Weapon.level_weapon_boomerang:
                case Weapon.level_weapon_upshot:
                    return 3;
                default:
                    return 2;
            }
        }
    }
}
