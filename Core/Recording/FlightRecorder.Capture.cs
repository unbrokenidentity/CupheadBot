using System;
using UnityEngine;

namespace CupheadBot
{
    public static partial class FlightRecorder
    {
        private static void UpdateSessionHeader(WorldState state)
        {
            var level = Level.Current;
            var cam = CupheadLevelCamera.Current;
            _hasSessionHeader = true;
            _header = new SessionHeader
            {
                Level = level != null ? level.CurrentLevel : Levels.Veggies,
                SceneName = SceneLoader.SceneName,
                Difficulty = level != null ? level.mode : Level.Mode.Normal,
                Mode = state.Mode,
                LevelTime = level != null ? level.LevelTime : 0f,
                IsDicePalace = Level.IsDicePalace,
                IsDicePalaceMain = Level.IsDicePalaceMain,
                IsChessBoss = state.IsChessBoss,
                IsTowerOfPower = Level.IsTowerOfPower,
                IsGraveyard = Level.IsGraveyard,
                CameraRotates = level != null && level.CameraRotates,
                RotateControlsWithCamera = SettingsData.Data != null && SettingsData.Data.rotateControlsWithCamera,
                ArenaLeft = state.ArenaLeft,
                ArenaRight = state.ArenaRight,
                ArenaGround = state.ArenaGround,
                ArenaCeiling = state.ArenaCeiling,
                PitY = state.PitY,
                CamBounds = cam != null ? cam.Bounds : new Rect(),
                CamRotZ = Camera.main != null ? Camera.main.transform.eulerAngles.z : 0f,
                IsChalice = state.IsChalice,
                PrimaryWeapon = state.PrimaryWeapon,
                SecondaryWeapon = state.SecondaryWeapon,
                EquippedSuper = state.EquippedSuper,
                EquippedCharm = state.EquippedCharm,
                CurseCharmLevel = state.CurseCharmLevel,
                HasSmokeDash = state.HasSmokeDash,
                HasFloatCharm = state.HasFloatCharm,
                MaxHP = state.PlayerMaxHP,
                ActiveHintModule = BossHints.GetActiveModuleName(),
                UnityFixedDelta = Time.fixedDeltaTime,
                CupheadFixedDelta = CupheadTime.FixedDelta,
                GlobalSpeed = CupheadTime.GlobalSpeed,
                PauseState = PauseManager.state
            };
        }

        private static void FillSlot(
            FrameSlot s,
            WorldState state,
            float rawAxisX,
            float rawAxisY,
            bool shoot,
            bool jump,
            bool dash,
            bool lockAim,
            bool super,
            bool switchWeapon,
            string stepSource)
        {
            s.Valid = true;
            s.Tick = _tickCounter;
            s.FrameCount = Time.frameCount;
            s.LevelTime = (Level.Current != null) ? Level.Current.LevelTime : 0f;
            s.StepSource = stepSource;
            s.Mode = state.Mode;

            s.HP = state.PlayerHP;
            s.CanTakeDamage = state.CanTakeDamage;
            s.IsPostHitInvuln = state.IsPostHitInvuln;
            s.Grounded = state.Grounded;
            s.Dashing = state.Dashing;
            s.Ducking = state.Ducking;
            s.VelYNorm = state.VelYNorm;
            s.JumpState = state.JumpState;
            s.JumpHoldTimer = state.JumpHoldTimer;
            s.FloatTimer = state.FloatTimer;
            s.TimeInAir = state.TimeInAir;
            s.DashState = state.DashState;
            s.DashTimer = state.DashTimer;
            s.TimeSinceGroundDash = state.TimeSinceGroundDash;
            s.ChaliceDoubleJumped = state.ChaliceDoubleJumped;
            s.IsChaliceDuckDash = state.IsChaliceDuckDash;
            s.ChaliceParryCooldown = state.ChaliceParryCooldown;
            s.ChaliceParryCooldownTimer = state.ChaliceParryCooldownTimer;
            s.GravityReversed = state.GravityReversed;
            s.ControlsReversed = state.ControlsReversed;
            s.ChaliceShieldOn = state.ChaliceShieldOn;
            s.ColliderStateName = state.ColliderStateName;
            s.ParryControllerState = state.ParryControllerStateName;
            s.BufferedInputName = state.BufferedInputName;
            s.BufferTimer = state.BufferTimer;

            s.MotorAllowInput = state.MotorAllowInput;
            s.GroundHitState = state.GroundHitState;
            s.GroundForceX = state.GroundForceX;
            s.AirForceX = state.AirForceX;
            s.WeaponExFiring = state.WeaponExFiring;
            s.WeaponExAirAble = state.WeaponExAirAble;
            s.PlaneDamageStun = state.PlaneDamageStun;

            s.PlaneShrunk = state.PlaneShrunk;
            s.PlaneShrinkState = state.PlaneShrinkState;
            s.PlaneShrinkCooldown = state.PlaneShrinkCooldown;
            s.PlaneWeaponBusy = state.PlaneWeaponBusy;
            s.PlaneParrying = state.PlaneParrying;
            s.PlaneParryState = state.PlaneParryState;
            s.PlaneParryCooldown = state.PlaneParryCooldown;
            s.PlaneIsStoned = state.PlaneIsStoned;
            s.PlaneTargetPos = state.PlaneTargetPos;
            s.PlaneExternalForce = state.PlaneExternalForce;

            s.ActiveWeapon = (state.Mode == PlayerMode.Plane) ? state.PlaneWeapon : state.CurrentWeapon;
            s.ChargeTicks = (state.Mode == PlayerMode.Plane) ? 0 : GroundCombat.CurrentChargeTicks;
            s.SuperMeter = state.SuperMeter;
            s.BossRemainingHP = state.BossRemainingHP;
            s.BossMaxHP = state.BossMaxHP;

            s.PlayerPos = state.PlayerPos;
            s.PlayerBounds = state.PlayerBounds;
            s.RawAxisX = rawAxisX;
            s.RawAxisY = rawAxisY;
            s.AxisX = BotInput.AxisX;
            s.AxisY = BotInput.AxisY;
            s.BtnShoot = shoot;
            s.BtnJump = jump;
            s.BtnDash = dash;
            s.BtnLock = lockAim;
            s.BtnSuper = super;
            s.BtnSwitch = switchWeapon;

            s.HasSolidFloor = state.HasSolidFloor;
            s.FloorIsDangerous = state.FloorIsDangerous;
            s.PitY = state.PitY;
            s.Hints = BossHints.Current;
            s.BossDebugState = BossHints.GetDebugState(state);

            if (state.Mode == PlayerMode.Plane)
            {
                s.AnyGroundSafe = false;
                s.ChosenAction = PlaneBrain.LastAction;
                s.WinnerPlan = PlaneBrain.LastPlanSequence;
                s.CandidateCount = PlaneBrain.LastCandidateCount;
                for (int i = 0; i < s.CandidateCount; i++)
                    s.Candidates[i] = PlaneBrain.LastCandidates[i];
                s.RootStatusCount = PlaneBrain.LastRootStatusCount;
                for (int i = 0; i < s.RootStatusCount; i++)
                    s.RootStatuses[i] = PlaneBrain.LastRootStatuses[i];
            }
            else
            {
                s.AnyGroundSafe = GroundBrain.LastAnyGroundSafe;
                s.ChosenAction = GroundBrain.LastAction;
                s.WinnerPlan = GroundBrain.LastPlanSequence;
                s.CandidateCount = GroundBrain.LastCandidateCount;
                for (int i = 0; i < s.CandidateCount; i++)
                    s.Candidates[i] = GroundBrain.LastCandidates[i];
                s.RootStatusCount = GroundBrain.LastRootStatusCount;
                for (int i = 0; i < s.RootStatusCount; i++)
                    s.RootStatuses[i] = GroundBrain.LastRootStatuses[i];
            }

            s.PlatformCount = Mathf.Min(state.Platforms.Count, s.Platforms.Length);
            for (int i = 0; i < s.PlatformCount; i++)
            {
                s.Platforms[i] = state.Platforms[i];
                s.PlatformDying[i] = BossHints.IsPlatformDying(state, i);
            }

            s.ParryCount = Mathf.Min(state.Parryables.Count, s.Parries.Length);
            for (int i = 0; i < s.ParryCount; i++)
                s.Parries[i] = state.Parryables[i];

            CopyNearestHazards(state, s);
            FillTelemetry(s, state);
            s.Anomalies = ComputeAnomalies(s, state);
        }

        private static AnomalyFlags ComputeAnomalies(FrameSlot s, WorldState state)
        {
            AnomalyFlags flags = AnomalyFlags.None;
            if (state.FloorIsDangerous != _prevFloorDanger)
                flags |= AnomalyFlags.FloorFlip;

            if (BotInput.IsControlling() && s.CandidateCount > 0)
            {
                var w = s.Candidates[0];
                if (w.AnyHit) flags |= AnomalyFlags.NoSafePath;
                if (w.EscapeWays == 0 && !w.AnyHit) flags |= AnomalyFlags.Trapped;
            }

            if (s.SimAudit[0].Valid && s.SimAudit[0].PlayerDist > 15f) flags |= AnomalyFlags.SimPlayerErr;
            if (s.SimAudit[1].Valid && s.SimAudit[1].PlayerDist > 25f) flags |= AnomalyFlags.SimPlayerErr;
            if (s.SimAudit[3].Valid && s.SimAudit[3].PlayerDist > 40f) flags |= AnomalyFlags.SimPlayerErr;

            if (s.SimAudit[1].Valid && s.SimAudit[1].WorstHazDist > 35f) flags |= AnomalyFlags.SimHazErr;
            if (s.SimAudit[3].Valid && s.SimAudit[3].WorstHazDist > 65f) flags |= AnomalyFlags.SimHazErr;

            bool hitThisOrPrevTick = (_lastHookDamageTick == _tickCounter - 1) || (state.PlayerHP < _prevHp);
            if (_tickCounter - _lastParryPressTick <= 4 && hitThisOrPrevTick)
                flags |= AnomalyFlags.ParryFail;

            return flags;
        }

        private static void FillTelemetry(FrameSlot s, WorldState state)
        {
            for (int i = 0; i < SimAuditCount; i++)
                s.SimAudit[i] = default(SimAuditEntry);

            LastSimErrValid = false;
            LastSimErrPlayer = 0f;
            LastSimErrWorstHazard = 0f;
            LastSimErrHazardName = "";

            if (!BotInput.IsControlling())
                return;

            for (int hi = 0; hi < SimAuditCount; hi++)
            {
                int horizonTicks = PredOffsets[hi] + 1;
                int targetTick = _tickCounter - horizonTicks;
                PredSnapshot snap = FindPredSnapshot(targetTick, state.Mode);
                if (snap == null) continue;

                Vector2 predPos = snap.PredPos[hi];
                float dx = state.PlayerPos.x - predPos.x;
                float dy = state.PlayerPos.y - predPos.y;
                float pDist = Mathf.Sqrt(dx * dx + dy * dy);

                float worstErr = 0f;
                float worstDx = 0f;
                float worstDy = 0f;
                string worstName = "";
                bool anyMatch = false;

                int rowBase = hi * PredHazardCap;
                for (int k = 0; k < snap.HazardCount; k++)
                {
                    int id = snap.HazardIds[k];
                    for (int h = 0; h < state.Hazards.Count; h++)
                    {
                        TrackedEntity haz = state.Hazards[h];
                        if (haz.InstanceId != id) continue;

                        Vector2 actual = haz.HasSmoothRoot
                            ? haz.RootSmoothPos + haz.RootLocalOffset
                            : (haz.IsObb ? haz.ObbCenter : (Vector2)haz.Bounds.center);
                        float hdx = actual.x - snap.HazardX[rowBase + k];
                        float hdy = actual.y - snap.HazardY[rowBase + k];
                        float err = Mathf.Sqrt(hdx * hdx + hdy * hdy);
                        if (!anyMatch || err > worstErr)
                        {
                            worstErr = err;
                            worstDx = hdx;
                            worstDy = hdy;
                            worstName = snap.HazardNames[k] ?? "";
                            anyMatch = true;
                        }
                        break;
                    }
                }

                s.SimAudit[hi] = new SimAuditEntry
                {
                    Valid = true,
                    HorizonTicks = horizonTicks,
                    PlayerDx = dx,
                    PlayerDy = dy,
                    PlayerDist = pDist,
                    PredGrounded = snap.PredGrounded[hi],
                    PredDashing = snap.PredDashing[hi],
                    PredVelYNorm = snap.PredVelYNorm[hi],
                    WorstHazDist = worstErr,
                    WorstHazDx = worstDx,
                    WorstHazDy = worstDy,
                    WorstHazName = worstName
                };

                if (hi == SimAuditCount - 1)
                {
                    LastSimErrValid = true;
                    LastSimErrPlayer = pDist;
                    LastSimErrWorstHazard = worstErr;
                    LastSimErrHazardName = worstName;
                }
            }

            if (!state.InLevel || !state.Started)
                return;

            int stepOff = (s.StepSource != null && s.StepSource.EndsWith("Sub")) ? Plugin.SubstepsThisFrame : 0;

            // Record current prediction snapshot for future multi-horizon verification
            PredSnapshot cur = _predRing[_predHead];
            cur.Valid = true;
            cur.Tick = _tickCounter;
            cur.Mode = state.Mode;

            if (state.Mode == PlayerMode.Plane)
            {
                for (int hi = 0; hi < SimAuditCount; hi++)
                {
                    int tOff = Mathf.Min(PredOffsets[hi] + stepOff, PlaneBrain.PredictedPath.Length - 1);
                    cur.PredPos[hi] = PlaneBrain.PredictedPath.Length > tOff ? PlaneBrain.PredictedPath[tOff] : state.PlayerPos;
                    cur.PredGrounded[hi] = false;
                    cur.PredDashing[hi] = PlaneBrain.PredictedShrunk[tOff];
                    cur.PredVelYNorm[hi] = 0f;
                }

                int count = Mathf.Min(PlaneFrameCache.HazardCount, PredHazardCap);
                cur.HazardCount = count;
                for (int k = 0; k < count; k++)
                {
                    TrackedEntity hz = state.Hazards[PlaneFrameCache.HazardSourceIndices[k]];
                    cur.HazardIds[k] = hz.InstanceId;
                    cur.HazardNames[k] = hz.Name;
                    for (int hi = 0; hi < SimAuditCount; hi++)
                    {
                        int hazTick = Mathf.Min(PredOffsets[hi] + stepOff, PlaneManeuvers.TotalHorizon - 1);
                        int baseIdx = hazTick * PlaneFrameCache.HazardCount;
                        BakedPlaneHazard bh = PlaneFrameCache.Hazards[baseIdx + k];
                        cur.HazardX[hi * PredHazardCap + k] = bh.CenterX;
                        cur.HazardY[hi * PredHazardCap + k] = bh.CenterY;
                    }
                }
            }
            else
            {
                for (int hi = 0; hi < SimAuditCount; hi++)
                {
                    int tOff = Mathf.Min(PredOffsets[hi] + stepOff, GroundBrain.PredictedPath.Length - 1);
                    cur.PredPos[hi] = GroundBrain.PredictedPath.Length > tOff ? GroundBrain.PredictedPath[tOff] : state.PlayerPos;
                    cur.PredGrounded[hi] = GroundBrain.PredictedGrounded[tOff];
                    cur.PredDashing[hi] = GroundBrain.PredictedDashing[tOff];
                    cur.PredVelYNorm[hi] = GroundBrain.PredictedVelYNorm[tOff];
                }

                int count = Mathf.Min(SimFrameCache.HazardCount, PredHazardCap);
                cur.HazardCount = count;
                for (int k = 0; k < count; k++)
                {
                    TrackedEntity hz = state.Hazards[SimFrameCache.HazardSourceIndices[k]];
                    cur.HazardIds[k] = hz.InstanceId;
                    cur.HazardNames[k] = hz.Name;
                    for (int hi = 0; hi < SimAuditCount; hi++)
                    {
                        int hazTick = Mathf.Min(PredOffsets[hi] + stepOff, GroundManeuvers.TotalHorizon - 1);
                        int baseIdx = hazTick * SimFrameCache.HazardCount;
                        BakedHazard bh = SimFrameCache.Hazards[baseIdx + k];
                        cur.HazardX[hi * PredHazardCap + k] = bh.CenterX;
                        cur.HazardY[hi * PredHazardCap + k] = bh.CenterY;
                    }
                }
            }

            _predHead = (_predHead + 1) % PredRingSize;
        }

        private static PredSnapshot FindPredSnapshot(int tick, PlayerMode mode)
        {
            for (int i = 0; i < PredRingSize; i++)
            {
                PredSnapshot snap = _predRing[i];
                if (snap.Valid && snap.Tick == tick && snap.Mode == mode)
                    return snap;
            }
            return null;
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
            dst.FrameCount = src.FrameCount;
            dst.LevelTime = src.LevelTime;
            dst.StepSource = src.StepSource;
            dst.Mode = src.Mode;
            dst.HP = src.HP;
            dst.CanTakeDamage = src.CanTakeDamage;
            dst.IsPostHitInvuln = src.IsPostHitInvuln;
            dst.Grounded = src.Grounded;
            dst.Dashing = src.Dashing;
            dst.Ducking = src.Ducking;
            dst.VelYNorm = src.VelYNorm;
            dst.JumpState = src.JumpState;
            dst.JumpHoldTimer = src.JumpHoldTimer;
            dst.FloatTimer = src.FloatTimer;
            dst.TimeInAir = src.TimeInAir;
            dst.DashState = src.DashState;
            dst.DashTimer = src.DashTimer;
            dst.TimeSinceGroundDash = src.TimeSinceGroundDash;
            dst.ChaliceDoubleJumped = src.ChaliceDoubleJumped;
            dst.IsChaliceDuckDash = src.IsChaliceDuckDash;
            dst.ChaliceParryCooldown = src.ChaliceParryCooldown;
            dst.ChaliceParryCooldownTimer = src.ChaliceParryCooldownTimer;
            dst.GravityReversed = src.GravityReversed;
            dst.ControlsReversed = src.ControlsReversed;
            dst.ChaliceShieldOn = src.ChaliceShieldOn;
            dst.ColliderStateName = src.ColliderStateName;
            dst.ParryControllerState = src.ParryControllerState;
            dst.BufferedInputName = src.BufferedInputName;
            dst.BufferTimer = src.BufferTimer;
            dst.MotorAllowInput = src.MotorAllowInput;
            dst.GroundHitState = src.GroundHitState;
            dst.GroundForceX = src.GroundForceX;
            dst.AirForceX = src.AirForceX;
            dst.WeaponExFiring = src.WeaponExFiring;
            dst.WeaponExAirAble = src.WeaponExAirAble;
            dst.PlaneDamageStun = src.PlaneDamageStun;
            dst.PlaneShrunk = src.PlaneShrunk;
            dst.PlaneShrinkState = src.PlaneShrinkState;
            dst.PlaneShrinkCooldown = src.PlaneShrinkCooldown;
            dst.PlaneWeaponBusy = src.PlaneWeaponBusy;
            dst.PlaneParrying = src.PlaneParrying;
            dst.PlaneParryState = src.PlaneParryState;
            dst.PlaneParryCooldown = src.PlaneParryCooldown;
            dst.PlaneIsStoned = src.PlaneIsStoned;
            dst.PlaneTargetPos = src.PlaneTargetPos;
            dst.PlaneExternalForce = src.PlaneExternalForce;
            dst.ActiveWeapon = src.ActiveWeapon;
            dst.ChargeTicks = src.ChargeTicks;
            dst.SuperMeter = src.SuperMeter;
            dst.BossRemainingHP = src.BossRemainingHP;
            dst.BossMaxHP = src.BossMaxHP;
            dst.PlayerPos = src.PlayerPos;
            dst.PlayerBounds = src.PlayerBounds;
            dst.RawAxisX = src.RawAxisX;
            dst.RawAxisY = src.RawAxisY;
            dst.AxisX = src.AxisX;
            dst.AxisY = src.AxisY;
            dst.BtnShoot = src.BtnShoot;
            dst.BtnJump = src.BtnJump;
            dst.BtnDash = src.BtnDash;
            dst.BtnLock = src.BtnLock;
            dst.BtnSuper = src.BtnSuper;
            dst.BtnSwitch = src.BtnSwitch;
            dst.HasSolidFloor = src.HasSolidFloor;
            dst.FloorIsDangerous = src.FloorIsDangerous;
            dst.PitY = src.PitY;
            dst.AnyGroundSafe = src.AnyGroundSafe;
            dst.ChosenAction = src.ChosenAction;
            dst.WinnerPlan = src.WinnerPlan;
            dst.BossDebugState = src.BossDebugState;
            dst.Hints = src.Hints;
            dst.Anomalies = src.Anomalies;
            dst.CandidateCount = src.CandidateCount;
            Array.Copy(src.Candidates, dst.Candidates, src.CandidateCount);
            dst.RootStatusCount = src.RootStatusCount;
            Array.Copy(src.RootStatuses, dst.RootStatuses, src.RootStatusCount);
            dst.HazardCount = src.HazardCount;
            Array.Copy(src.Hazards, dst.Hazards, src.HazardCount);
            dst.PlatformCount = src.PlatformCount;
            Array.Copy(src.Platforms, dst.Platforms, src.PlatformCount);
            Array.Copy(src.PlatformDying, dst.PlatformDying, src.PlatformCount);
            dst.ParryCount = src.ParryCount;
            Array.Copy(src.Parries, dst.Parries, src.ParryCount);
            Array.Copy(src.SimAudit, dst.SimAudit, SimAuditCount);
        }
    }
}