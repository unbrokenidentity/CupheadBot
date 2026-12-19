using UnityEngine;

namespace CupheadBot
{
    internal sealed class OldManHints : BossHintModule
    {
        private OldManLevelOldMan _oldMan;
        private OldManLevelPlatformManager _oldManPlatMgr;
        private OldManLevelGnomeLeader _gnomeLeader;
        private OldManLevelSpikeFloor[] _spikeFloors = new OldManLevelSpikeFloor[0];
        private readonly bool[] _oldManPlatDestroyed = new bool[5];
        private OldManLevelStomachPlatform[] _stomachPlats = new OldManLevelStomachPlatform[0];

        public override int GetMaxRefreshCooldown()
        {
            // Poll faster during the transition into phase 3 until stomach platforms appear
            return (_oldMan == null && _stomachPlats.Length == 0) ? 30 : RefreshInterval;
        }

        public override void ClearRefs()
        {
            _oldMan = null;
            _oldManPlatMgr = null;
            _gnomeLeader = null;
            _spikeFloors = new OldManLevelSpikeFloor[0];
            for (int i = 0; i < _oldManPlatDestroyed.Length; i++)
                _oldManPlatDestroyed[i] = false;
            _stomachPlats = new OldManLevelStomachPlatform[0];
        }

        public override void CacheComponents()
        {
            if (_oldMan == null) _oldMan = Object.FindObjectOfType<OldManLevelOldMan>();
            if (_oldManPlatMgr == null) _oldManPlatMgr = Object.FindObjectOfType<OldManLevelPlatformManager>();
            if (_oldMan != null && _spikeFloors.Length == 0)
                _spikeFloors = Object.FindObjectsOfType<OldManLevelSpikeFloor>();

            if (_oldMan == null)
            {
                if (_gnomeLeader == null) _gnomeLeader = Object.FindObjectOfType<OldManLevelGnomeLeader>();
                if (_gnomeLeader != null && _gnomeLeader.gameObject.activeInHierarchy && _stomachPlats.Length == 0)
                    _stomachPlats = Object.FindObjectsOfType<OldManLevelStomachPlatform>();
            }
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            if (_oldMan != null)
            {
                hints.ForceFloorDangerous = true;
                if (_oldMan.state == OldManLevelOldMan.State.Goose)
                {
                    hints.PreferLowPlatforms = true;
                }
                else if (_oldMan.state == OldManLevelOldMan.State.Bear)
                {
                    hints.HasPreferredX = true;
                    hints.PreferredX = -220f;
                }
                return;
            }

            if ((_gnomeLeader != null && _gnomeLeader.gameObject.activeInHierarchy) || _stomachPlats.Length > 0)
            {
                hints.ForceFloorDangerous = true;
                hints.HasPreferredX = true;
                hints.PreferredX = -473f;

                for (int i = 0; i < _stomachPlats.Length; i++)
                {
                    var sp = _stomachPlats[i];
                    if (sp != null && sp.gameObject.activeInHierarchy && sp.animator != null && sp.animator.GetBool("IsBell"))
                    {
                        hints.HasPendingParrySwitch = true;
                        hints.PendingParrySwitchPos = sp.GetTonguePos();
                        break;
                    }
                }
            }
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            for (int i = 0; i < _spikeFloors.Length; i++)
            {
                var sp = _spikeFloors[i];
                if (sp == null || !sp.gameObject.activeInHierarchy) continue;

                if (sp.spikeState == OldManLevelSpikeFloor.SpikeState.Spiked)
                {
                    Vector3 c = new Vector3(sp.transform.position.x, state.ArenaGround + 40f, 0f);
                    Vector3 sz = new Vector3(68f, 95f, 0f);
                    var syn = new TrackedEntity
                    {
                        InstanceId = sp.gameObject.GetInstanceID() ^ 0x51A9E1,
                        RootInstanceId = sp.gameObject.GetInstanceID(),
                        Name = "Syn_SpikeFloor",
                        Bounds = new Bounds(c, sz),
                        Velocity = Vector2.zero,
                        Acceleration = Vector2.zero,
                        IsHazard = true,
                        IsSynthetic = true
                    };
                    state.Hazards.Add(syn);
                    state.AllDebug.Add(syn);
                }
            }
        }

        public override bool IsPlatformDying(WorldState state, TrackedEntity plat)
        {
            if (_oldManPlatMgr != null)
            {
                for (int i = 0; i < 5; i++)
                {
                    if (_oldManPlatDestroyed[i]) continue;

                    Transform t = null;
                    try
                    {
                        t = _oldManPlatMgr.GetPlatform(i);
                    }
                    catch
                    {
                        _oldManPlatDestroyed[i] = true;
                        continue;
                    }

                    if (t == null)
                    {
                        _oldManPlatDestroyed[i] = true;
                        continue;
                    }

                    if (Mathf.Abs(t.position.x - plat.Bounds.center.x) < 40f)
                    {
                        if (_oldManPlatMgr.PlatformRemoved(i))
                            return true;
                    }
                }
            }

            for (int i = 0; i < _stomachPlats.Length; i++)
            {
                var sp = _stomachPlats[i];
                if (sp == null || !sp.gameObject.activeInHierarchy) continue;
                if (Mathf.Abs(sp.transform.position.x - plat.Bounds.center.x) < 95f)
                {
                    if (sp.isTargeted || !sp.isActivated)
                        return true;
                }
            }

            return false;
        }
    }
}