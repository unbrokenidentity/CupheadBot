using System;
using UnityEngine;

namespace CupheadBot
{
    public static partial class FlightRecorder
    {
        private static void FillSlot(FrameSlot s, WorldState state, bool jump, bool dash, bool lockAim, bool super)
        {
            s.Valid = true;
            s.Tick = _tickCounter;
            s.LevelTime = (Level.Current != null) ? Level.Current.LevelTime : 0f;
            s.Mode = state.Mode;

            s.HP = state.PlayerHP;
            s.CanTakeDamage = state.CanTakeDamage;
            s.Grounded = state.Grounded;
            s.Dashing = state.Dashing;
            s.Ducking = state.Ducking;
            s.VelYNorm = state.VelYNorm;
            s.JumpState = state.JumpState;
            s.DashState = state.DashState;

            s.PlayerPos = state.PlayerPos;
            s.PlayerBounds = state.PlayerBounds;
            s.AxisX = BotInput.AxisX;
            s.AxisY = BotInput.AxisY;
            s.BtnJump = jump;
            s.BtnDash = dash;
            s.BtnLock = lockAim;
            s.BtnSuper = super;

            s.HasSolidFloor = state.HasSolidFloor;
            s.FloorIsDangerous = state.FloorIsDangerous;
            s.PitY = state.PitY;
            s.Hints = BossHints.Current;

            if (state.Mode == PlayerMode.Plane)
            {
                s.AnyGroundSafe = false;
                s.ChosenAction = PlaneBrain.LastAction;
                s.CandidateCount = PlaneBrain.LastCandidateCount;
                for (int i = 0; i < s.CandidateCount; i++)
                    s.Candidates[i] = PlaneBrain.LastCandidates[i];
            }
            else
            {
                s.AnyGroundSafe = GroundBrain.LastAnyGroundSafe;
                s.ChosenAction = GroundBrain.LastAction;
                s.CandidateCount = GroundBrain.LastCandidateCount;
                for (int i = 0; i < s.CandidateCount; i++)
                    s.Candidates[i] = GroundBrain.LastCandidates[i];
            }

            s.PlatformCount = Mathf.Min(state.Platforms.Count, s.Platforms.Length);
            for (int i = 0; i < s.PlatformCount; i++)
                s.Platforms[i] = state.Platforms[i];

            s.ParryCount = Mathf.Min(state.Parryables.Count, s.Parries.Length);
            for (int i = 0; i < s.ParryCount; i++)
                s.Parries[i] = state.Parryables[i];

            // Store up to 12 closest hazards to the player
            CopyNearestHazards(state, s);
        }

        private static void CopyNearestHazards(WorldState state, FrameSlot s)
        {
            s.HazardCount = 0;
            Vector2 p = state.PlayerPos;
            int total = state.Hazards.Count;
            if (total <= s.Hazards.Length)
            {
                for (int i = 0; i < total; i++)
                    s.Hazards[s.HazardCount++] = state.Hazards[i];
                return;
            }

            // Simple selection of nearest hazards without allocations
            for (int k = 0; k < s.Hazards.Length; k++)
            {
                float bestDist = float.MaxValue;
                int bestIdx = -1;
                for (int i = 0; i < total; i++)
                {
                    int id = state.Hazards[i].InstanceId;
                    bool already = false;
                    for (int j = 0; j < s.HazardCount; j++)
                    {
                        if (s.Hazards[j].InstanceId == id) { already = true; break; }
                    }
                    if (already) continue;

                    float d = ((Vector2)state.Hazards[i].Bounds.center - p).sqrMagnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    s.Hazards[s.HazardCount++] = state.Hazards[bestIdx];
            }
        }

        private static void CopySlot(FrameSlot src, FrameSlot dst)
        {
            dst.Valid = src.Valid;
            dst.Tick = src.Tick;
            dst.LevelTime = src.LevelTime;
            dst.Mode = src.Mode;
            dst.HP = src.HP;
            dst.CanTakeDamage = src.CanTakeDamage;
            dst.Grounded = src.Grounded;
            dst.Dashing = src.Dashing;
            dst.Ducking = src.Ducking;
            dst.VelYNorm = src.VelYNorm;
            dst.JumpState = src.JumpState;
            dst.DashState = src.DashState;
            dst.PlayerPos = src.PlayerPos;
            dst.PlayerBounds = src.PlayerBounds;
            dst.AxisX = src.AxisX;
            dst.AxisY = src.AxisY;
            dst.BtnJump = src.BtnJump;
            dst.BtnDash = src.BtnDash;
            dst.BtnLock = src.BtnLock;
            dst.BtnSuper = src.BtnSuper;
            dst.HasSolidFloor = src.HasSolidFloor;
            dst.FloorIsDangerous = src.FloorIsDangerous;
            dst.PitY = src.PitY;
            dst.AnyGroundSafe = src.AnyGroundSafe;
            dst.ChosenAction = src.ChosenAction;
            dst.Hints = src.Hints;
            dst.CandidateCount = src.CandidateCount;
            Array.Copy(src.Candidates, dst.Candidates, src.CandidateCount);
            dst.HazardCount = src.HazardCount;
            Array.Copy(src.Hazards, dst.Hazards, src.HazardCount);
            dst.PlatformCount = src.PlatformCount;
            Array.Copy(src.Platforms, dst.Platforms, src.PlatformCount);
            dst.ParryCount = src.ParryCount;
            Array.Copy(src.Parries, dst.Parries, src.ParryCount);
        }
    }
}