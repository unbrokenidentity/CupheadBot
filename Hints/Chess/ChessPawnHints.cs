using System.Reflection;
using UnityEngine;

namespace CupheadBot
{
    internal sealed class ChessPawnHints : BossHintModule
    {
        private static readonly FieldInfo _chessNoHeadField =
            typeof(ChessPawnLevelPawn).GetField("noHeadCollider", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo _chessHeadField =
            typeof(ChessPawnLevelPawn).GetField("collider", BindingFlags.Instance | BindingFlags.NonPublic);

        private ChessPawnLevelPawn[] _chessPawns = new ChessPawnLevelPawn[0];

        public override void ClearRefs()
        {
            _chessPawns = new ChessPawnLevelPawn[0];
        }

        public override void CacheComponents()
        {
            if (_chessPawns.Length == 0)
                _chessPawns = Object.FindObjectsOfType<ChessPawnLevelPawn>();
        }

        public override void UpdateHints(WorldState state, ref TacticalHints hints)
        {
            hints.ChessParryFromAboveOnly = true;
        }

        public override void InjectSyntheticHazards(WorldState state)
        {
            for (int i = 0; i < _chessPawns.Length; i++)
            {
                var p = _chessPawns[i];
                if (p == null || !p.gameObject.activeInHierarchy || !p.inUse) continue;

                if (!p.CanParry && p.transform.position.y < state.ArenaGround + 160f)
                {
                    var headCol = _chessHeadField?.GetValue(p) as Collider2D;
                    var bodyCol = _chessNoHeadField?.GetValue(p) as BoxCollider2D;
                    bool neitherEnabled = (headCol == null || !headCol.enabled) && (bodyCol == null || !bodyCol.enabled);

                    if (neitherEnabled)
                    {
                        float runSpd = Mathf.Abs(p.speed) > 1f
                            ? p.speed
                            : Mathf.Sign(state.PlayerPos.x - p.transform.position.x) * 845f;

                        Vector3 c = new Vector3(p.transform.position.x, state.ArenaGround + 31f, 0f);
                        Vector3 sz = new Vector3(56f, 104f, 0f);
                        var syn = new TrackedEntity
                        {
                            InstanceId = p.gameObject.GetInstanceID() ^ 0x4F1A2B,
                            RootInstanceId = p.gameObject.GetInstanceID(),
                            Name = "Syn_ChessBody",
                            Bounds = new Bounds(c, sz),
                            Velocity = new Vector2(runSpd, 0f),
                            Acceleration = Vector2.zero,
                            IsHazard = true,
                            IsSynthetic = true
                        };
                        state.Hazards.Add(syn);
                        state.AllDebug.Add(syn);
                    }
                }
            }
        }

        public bool IsPawnWaitingOnFloor(int rootInstanceId, float arenaGround, out float pawnX)
        {
            pawnX = 0f;
            for (int i = 0; i < _chessPawns.Length; i++)
            {
                var p = _chessPawns[i];
                if (p == null) continue;
                if (p.gameObject.GetInstanceID() == rootInstanceId)
                {
                    if (p.inUse && Mathf.Abs(p.speed) < 1f && p.transform.position.y < arenaGround + 120f)
                    {
                        pawnX = p.transform.position.x;
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        public bool TryGetPawnRunDir(
            int rootInstanceId, float playerX, float arenaGround, out float dirToPlayer, out bool isWaitingOnFloor)
        {
            dirToPlayer = 0f;
            isWaitingOnFloor = false;
            for (int i = 0; i < _chessPawns.Length; i++)
            {
                var p = _chessPawns[i];
                if (p == null || !p.inUse) continue;
                if (p.gameObject.GetInstanceID() == rootInstanceId)
                {
                    float dx = playerX - p.transform.position.x;
                    dirToPlayer = (dx >= 0f) ? 1f : -1f;
                    isWaitingOnFloor = Mathf.Abs(p.speed) < 1f && p.transform.position.y < arenaGround + 120f;
                    return true;
                }
            }
            return false;
        }
    }
}