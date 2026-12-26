using UnityEngine;

namespace CupheadBot
{
    internal static class PlaneCombat
    {
        private static int _switchCooldown = 0;
        private static bool _wasSwitchPressed = false;

        public static void ResetState()
        {
            _switchCooldown = 0;
            _wasSwitchPressed = false;
        }

        public static void DecideCombat(
            WorldState state,
            bool wantShrink,
            bool parry,
            bool bestSafe,
            float bestMinDist,
            bool panicSuper,
            out bool shoot,
            out bool super,
            out bool switchWeapon)
        {
            shoot = !BossHints.Current.HoldFire;
            super = panicSuper;
            switchWeapon = false;

            if (_switchCooldown > 0) _switchCooldown--;

            if (BossHints.Current.HoldFire || state.Targets.Count == 0 || state.PlaneIsStoned)
            {
                _wasSwitchPressed = false;
                return;
            }

            Vector2 pCenter = state.PlayerBounds.center;
            Vector2 targetPos = PlaneScorer.FindBestTarget(state);
            Vector2 d = targetPos - pCenter;

            bool isBomb = state.PlaneWeapon == Weapon.plane_weapon_bomb ||
                          state.PlaneWeapon == Weapon.plane_chalice_weapon_bomb;

            // Automatic Peashot <-> Bomb switching based on relative target geometry
            if (_switchCooldown <= 0 && !_wasSwitchPressed &&
                state.PlaneCanSwitchToBomb &&
                state.EquippedCharm != Charm.charm_curse &&
                !wantShrink && !state.PlaneShrunk && !state.PlaneWeaponBusy && !state.PlaneParrying)
            {
                bool hasHorizontalTarget = HasTargetInVerticalBand(state, pCenter, 85f);
                bool wantsBomb = !hasHorizontalTarget && d.y < -105f && d.x > -40f && d.x < 460f;
                bool wantsPeashot = hasHorizontalTarget || d.y > -55f || d.x > 520f || d.x < -80f;

                if ((!isBomb && wantsBomb) || (isBomb && wantsPeashot))
                {
                    switchWeapon = true;
                    _switchCooldown = 40;
                }
            }
            _wasSwitchPressed = switchWeapon;

            // Super / EX decision (only when safe, unshrunk, and not busy/parrying)
            if (bestSafe &&
                !wantShrink && !state.PlaneShrunk && !state.PlaneParrying && !state.PlaneWeaponBusy && !parry &&
                state.EquippedCharm != Charm.charm_EX)
            {
                if (state.SuperMeter >= 50f)
                {
                    if (state.IsChalice)
                    {
                        if (bestMinDist > 125f && d.x > -100f && d.x < 680f)
                            super = true;
                    }
                    else
                    {
                        // PlaneSuperBomb leaves the player vulnerable for up to 3s until impact
                        if (bestMinDist > 165f && d.x > -60f && d.x < 520f)
                            super = true;
                    }
                }
                else if (state.SuperMeter >= 10f && bestMinDist > 125f)
                {
                    if (isBomb)
                    {
                        if (d.x > 0f && d.x < 560f)
                            super = true;
                    }
                    else
                    {
                        if (d.x > 0f && Mathf.Abs(d.y) < 115f)
                            super = true;
                    }
                }
            }
            else if (state.EquippedCharm == Charm.charm_EX && bestSafe && bestMinDist > 125f &&
                     !wantShrink && !state.PlaneShrunk && !state.PlaneParrying && !state.PlaneWeaponBusy && !parry &&
                     state.SuperMeter >= 10f)
            {
                if (isBomb ? (d.x > 0f && d.x < 560f) : (d.x > 0f && Mathf.Abs(d.y) < 115f))
                    super = true;
            }
        }

        private static bool HasTargetInVerticalBand(WorldState state, Vector2 pCenter, float maxAbsDy)
        {
            for (int i = 0; i < state.Targets.Count; i++)
            {
                Vector2 tc = state.Targets[i].Bounds.center;
                if (tc.x > pCenter.x - 40f && Mathf.Abs(tc.y - pCenter.y) <= maxAbsDy)
                    return true;
            }
            return false;
        }
    }
}