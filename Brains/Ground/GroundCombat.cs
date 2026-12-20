using UnityEngine;

namespace CupheadBot
{
    internal static class GroundCombat
    {
        private static int _chargeTicks = 0;
        private static int _releaseTicks = 0;
        private static int _switchCooldown = 0;
        private static bool _wasSwitchPressed = false;

        public static void DecideCombat(
            WorldState state,
            GroundManeuver man,
            bool jump,
            bool dash,
            bool noHit,
            bool fallingDanger,
            float minHazardDist,
            ref float axisX,
            ref float axisY,
            out bool shoot,
            out bool lockAim,
            out bool super,
            out bool switchWeapon)
        {
            shoot = !BossHints.Current.HoldFire;
            lockAim = false;
            super = false;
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
                    lockAim = true;
                    axisX = (Mathf.Abs(d.x) > 55f) ? Mathf.Sign(d.x) : 0f;
                    if (d.y > Mathf.Abs(d.x) * 0.42f) axisY = 1f;
                    else if (d.y < -Mathf.Abs(d.x) * 0.42f) axisY = -1f;
                    if (axisX == 0f && axisY == 0f) axisX = 1f;
                }
                else
                {
                    if (d.y > Mathf.Abs(d.x) * 0.45f) axisY = 1f;
                    else if (!state.Grounded && d.y < -Mathf.Abs(d.x) * 0.45f) axisY = -1f;
                }
            }

            bool aligned = Mathf.Abs(d.y) < 90f || Mathf.Abs(d.x) < 90f || Mathf.Abs(Mathf.Abs(d.x) - Mathf.Abs(d.y)) < 90f;

            // Charge weapon handling
            if (state.CurrentWeapon == Weapon.level_weapon_charge)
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
                    if (_chargeTicks >= 64 && aligned && !dash && !state.Dashing)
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
                int curScore = ScoreWeaponForDistance(state.CurrentWeapon, distToTarget);
                int otherScore = ScoreWeaponForDistance(other, distToTarget);
                if (otherScore >= curScore + 2)
                {
                    switchWeapon = true;
                    _switchCooldown = 45;
                }
            }
            _wasSwitchPressed = switchWeapon;

            // Super Art vs EX (only fire when safe, grounded, and enough margin for EX knockback)
            bool safe = noHit && !fallingDanger && !dash && !state.Dashing;
            if (safe && state.Grounded && !state.FloorIsDangerous && !jump)
            {
                bool hasSuperArt = state.EquippedSuper != Super.None && state.EquippedCharm != Charm.charm_EX;
                if (hasSuperArt)
                {
                    if (state.SuperMeter >= 50f && minHazardDist > 110f &&
                        (aligned || state.EquippedSuper == Super.level_super_invincible || state.EquippedSuper == Super.level_super_chalice_shield))
                    {
                        super = true;
                    }
                    else if (state.SuperMeter >= 10f && state.BossRemainingHP > 0f && state.BossRemainingHP < 120f &&
                             minHazardDist > 165f && aligned)
                    {
                        super = true;
                    }
                }
                else if (state.SuperMeter >= 10f && minHazardDist > 165f && aligned)
                {
                    super = true;
                }
            }
        }

        private static int ScoreWeaponForDistance(Weapon w, float dist)
        {
            switch (w)
            {
                case Weapon.level_weapon_spreadshot:
                case Weapon.level_weapon_wide_shot:
                    return (dist < 340f) ? 5 : 1;
                case Weapon.level_weapon_homing:
                case Weapon.level_weapon_crackshot:
                    return (dist > 450f) ? 5 : 2;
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