using UnityEngine;

namespace CupheadBot
{
    internal sealed class DragonHints : BossHintModule
    {
        private DragonLevelTail _dragonTail;
        private DragonLevelLeftSideDragon _leftDragon;
        private DragonLevelDragon _dragon;

        public override int RefreshInterval => 25;

        public override void ClearRefs()
        {
            _dragonTail = null;
            _leftDragon = null;
            _dragon = null;
        }

        public override void CacheComponents()
        {
            if (_dragonTail == null) _dragonTail = Object.FindObjectOfType<DragonLevelTail>();
            if (_leftDragon == null) _leftDragon = Object.FindObjectOfType<DragonLevelLeftSideDragon>();
            if (_dragon == null) _dragon = Object.FindObjectOfType<DragonLevelDragon>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            hints.ForceFloorDangerous = true;
            hints.WallMarginOverride = 190f;
            hints.WallPenaltyScale = 0.8f;

            if (_dragon != null && _dragon.gameObject.activeInHierarchy)
            {
                hints.HasSafeBounds = true;
                hints.SafeLeft = state.ArenaLeft - 200f;
                hints.SafeRight = Mathf.Min(290f, _dragon.transform.position.x - 15f);
            }

            if (_dragonTail != null && _dragonTail.state == DragonLevelTail.State.Tail &&
                _dragonTail.transform.position.y > -1060f && state.PlayerPos.y < -20f)
            {
                hints.HasAvoidColumn = true;
                hints.AvoidX = _dragonTail.transform.position.x;
                hints.AvoidHalfWidth = 110f;
            }

            if (_leftDragon != null)
            {
                if (_leftDragon.state == DragonLevelLeftSideDragon.State.Fire)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = _leftDragon.transform.position.x + 170f;
                    hints.SafeRight = state.ArenaRight - 40f;
                    hints.PreferHighPlatforms = true;
                }
                else if (_leftDragon.state == DragonLevelLeftSideDragon.State.ThreeHeads)
                {
                    hints.HasSafeBounds = true;
                    hints.SafeLeft = _leftDragon.transform.position.x + 260f;
                    hints.SafeRight = state.ArenaRight - 40f;
                    hints.HasPreferredX = true;
                    hints.PreferredX = 160f;
                    if (state.PlayerPos.y > 0f)
                        hints.PreferHighPlatforms = true;
                }
            }
        }

        public override void PostProcessEntities(WorldState state)
        {
            bool isThreeHeads = _leftDragon != null &&
                                _leftDragon.state == DragonLevelLeftSideDragon.State.ThreeHeads;

            for (int i = state.Targets.Count - 1; i >= 0; i--)
            {
                if (state.Targets[i].Name.StartsWith("Dragon_Potion_Both"))
                    state.Targets.RemoveAt(i);
            }

            for (int i = 0; i < state.Hazards.Count; i++)
            {
                var hz = state.Hazards[i];
                if (hz.Name.StartsWith("Dragon_FireMarcher"))
                {
                    if (Mathf.Abs(hz.Velocity.y) > 80f || hz.Acceleration.y < -500f || hz.Bounds.center.y > -235f)
                    {
                        hz.MaxVelPredictT = -1f;
                        hz.MaxAccPredictT = -1f;
                        hz.StopAtGroundY = true;
                        hz.GroundStopCenterY = -250f;
                        hz.PostLandVelX = hz.Velocity.x;
                        hz.PostLandDelay = 0f;
                        if (hz.Acceleration.y > -500f)
                            hz.Acceleration = new Vector2(0f, -2100f);
                    }
                    else
                    {
                        hz.Velocity.y = 0f;
                        hz.Acceleration = Vector2.zero;
                    }
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name.StartsWith("Dragon_Potion_Both"))
                {
                    hz.Acceleration = Vector2.zero;
                    hz.MaxAccPredictT = 0f;
                    state.Hazards[i] = hz;
                    continue;
                }

                if (isThreeHeads &&
                    (hz.Name == "TopLayer" || hz.Name == "MidLayer" ||
                     hz.Name == "BottomLayer" || hz.Name == "Tail"))
                {
                    hz.Acceleration = Vector2.zero;
                    hz.MaxAccPredictT = 0f;
                    hz.MaxVelPredictT = hz.Name == "Tail" ? 0.06f : 0f;
                    state.Hazards[i] = hz;
                    continue;
                }

                if (hz.Name != "Torch") continue;

                if (hz.Bounds.size.y < 100f)
                {
                    Vector3 bCenter = hz.Bounds.center;
                    Vector3 bSize = hz.Bounds.size;
                    bSize.y = 100f;
                    hz.Bounds = new Bounds(bCenter, bSize);
                }

                // The middle head flamethrower grows from a small box to a near-arena-wide beam
                // in ~0.15s while its transform stays put. Model its predicted width growth so
                // the planner starts escaping before the full beam covers the arena.
                float targetRight = Mathf.Max(hz.Bounds.max.x, state.ArenaRight - 20f);
                float centerX = hz.Bounds.center.x;
                float halfX = hz.Bounds.extents.x;
                float desiredHalf = Mathf.Max(halfX, targetRight - centerX);
                float extra = desiredHalf - halfX;
                if (extra > 1f)
                {
                    hz.ExpandXMax = extra;
                    hz.ExpandXSpeed = Mathf.Max(extra / 0.15f, 3000f);
                    hz.ExpandXDelay = 0f;
                }
                hz.IsExactProjectile = true;
                hz.Velocity = Vector2.zero;
                hz.Acceleration = Vector2.zero;
                state.Hazards[i] = hz;
            }
        }

    }
}